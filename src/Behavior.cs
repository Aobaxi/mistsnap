using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Collections.Generic;
using System.Windows.Automation;
using Microsoft.Win32;
using F = System.Windows.Forms;
using G = System.Drawing;
using R = System.Drawing.Rectangle;
using IO = System.IO.Path;

partial class Mist
{
    [Flags]
    enum Option
    {
        Window = 1,
        Snap = 2,
        Quiet = 4,
        Fade = 8,
        Recent = 16,
        Tuck = 32,
        // Older preference files do not have this bit, so the tray is visible on upgrade.
        HideTray = 64
    }
    const Option Standard = Option.Window | Option.Snap | Option.Quiet;
    static Option behavior = Standard;
    static string OptionFile
    {
        get {
            return IO.Combine(home, "behavior.ini");
        }
    }
    static bool Uses(Option flag)
    {
        return (behavior & flag) != 0;
    }
    static Option ReadOptions(string path)
    {
        foreach (string f in new[] { path, path + ".bak" })
        {
            try
            {
                int n;
                if (File.Exists(f) && int.TryParse(File.ReadAllText(f), out n) && n >= 0 && n < 128)
                    return f == path ? (Option)n : ((Option)n & ~Option.Recent);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        return Standard;
    }
    static void WriteOptions(string path, Option value)
    {
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var text = ((int)value).ToString();
            File.WriteAllText(tmp, text);
            if (File.ReadAllText(tmp) != text)
                throw new IOException();
            if (File.Exists(path))
            {
                File.Copy(path, path + ".bak", true);
                File.Replace(tmp, path, null);
            }
            else
                File.Move(tmp, path);
            if (File.ReadAllText(path) != text)
                throw new IOException();
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
    }
    static Border BehaviorPage(Skin t, Action back, Action<Option, bool> save, Action changeKeys = null,
                               string keyName = "Ctrl + Alt + S")
    {
        var col = new StackPanel { Width = MenuWidth };
        col.Children.Add(Row(t.Btn(Icon("left", t.text, 16), back, "返回", null, 28, 28), Gap(2),
                             Label("交互", t.text, 12)));
        col.Children.Add(Divider(t));
        col.Children.Add(
            t.Btn(Line(Caption(t, "keyboard", "快捷键"),
                       Row(KeyNameLabel(keyName, t.muted, 89), Gap(5), Icon("right", t.muted, 12))),
                  () =>
                  {
                      if (changeKeys != null)
                          changeKeys();
                  },
                  "截图快捷键", null, MenuWidth, MenuRow, null, 7));
        col.Children.Add(Divider(t));
        Action<Option, string, string, string> add = (flag, icon, text, hint) =>
        { col.Children.Add(SwitchRow(t, icon, text, Uses(flag), v => save(flag, v), hint)); };
        add(Option.Window, "crop", "智能选窗", "单击选中窗口范围，拖动自由框选");
        add(Option.Snap, "snap", "贴边吸附", "拖到屏幕边缘松手时吸附");
        add(Option.Quiet, "screen", "全屏时隐藏", "仅隐藏全屏应用所在屏幕的悬浮按钮");
        add(Option.Fade, "moon", "闲置淡出", "移开鼠标 4 秒后降低按钮不透明度");
        add(Option.Tuck, "edge", "贴边收纳", "拖至屏幕边缘，移开鼠标后收起，悬停展开");
        col.Children.Add(SwitchRow(t, "tray", "显示托盘图标", !Uses(Option.HideTray),
                                   visible => save(Option.HideTray, !visible),
                                   "左键截图，右键菜单。隐藏后可在悬浮球菜单恢复"));
        col.Children.Add(Divider(t));
        add(Option.Recent, "recent", "临时截图历史", "仅保留最近 6 张，关闭或退出即清空");
        var help = Label("只放内存，关闭或退出即清空", t.muted, 11);
        help.Margin = new Thickness(9, 4, 0, 4);
        col.Children.Add(help);
        return t.Panel(col, 12, 5);
    }
    void SetOption(Option flag, bool on)
    {
        try
        {
            if (flag == Option.HideTray)
                ChangeTray(on, SetTrayVisible, next => WriteOptions(OptionFile, next));
            else
                ChangeOption(flag, on, next => WriteOptions(OptionFile, next));
        }
        finally
        {
            WakeOrb();
        }
    }
    sealed class SessionOnlyException : IOException
    {
        public SessionOnlyException(Exception cause) : base("Session only", cause) {}
    }
    static void ChangeOption(Option flag, bool on, Action<Option> persist)
    {
        Option next = on ? behavior | flag : behavior & ~flag;
        if (flag == Option.Recent && !on)
        {
            ActivateOptions(next);
            try
            {
                persist(next);
            }
            catch (Exception err)
            {
                throw new SessionOnlyException(err);
            }
            return;
        }
        persist(next);
        ActivateOptions(next);
    }
    static void ActivateOptions(Option next)
    {
        behavior = next;
        if (!Uses(Option.Recent))
            Recent.Clear();
    }
    static G.Point Dock(G.Point p, int side, R work, int distance)
    {
        int x = p.X, y = p.Y;
        if (x <= work.Left + distance)
            x = work.Left;
        else if (x + side >= work.Right - distance)
            x = work.Right - side;
        if (y <= work.Top + distance)
            y = work.Top;
        else if (y + side >= work.Bottom - distance)
            y = work.Bottom - side;
        return new G.Point(x, y);
    }
    void DropOrb()
    {
        int side = (int)Math.Ceiling(Width * scale);
        var p = new G.Point((int)Math.Round(Left * scale), (int)Math.Round(Top * scale));
        var work = F.Screen.FromPoint(new G.Point(p.X + side / 2, p.Y + side / 2)).WorkingArea;
        if (Uses(Option.Snap))
            p = Dock(p, side, work, (int)(12 * scale));
        Place(p.X, p.Y, true);
        Remember();
    }
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int L, T, Rt, Bt;
        public R Value
        {
            get {
                return R.FromLTRB(L, T, Rt, Bt);
            }
        }
    }
    delegate bool EachWindow(IntPtr h, IntPtr param);
    [DllImport("user32")]
    static extern bool EnumWindows(EachWindow cb, IntPtr param);
    [DllImport("user32")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32")]
    static extern bool GetWindowRect(IntPtr h, out NativeRect r);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder text, int n);
    [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")]
    static extern int GetFrame(IntPtr h, int key, out NativeRect rect, int size);
    [DllImport("dwmapi", EntryPoint = "DwmGetWindowAttribute")]
    static extern int GetCloaked(IntPtr h, int key, out int hidden, int size);
    static R BoundsOf(IntPtr h)
    {
        if (h == IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h))
            return R.Empty;
        int hidden;
        if (GetCloaked(h, 14, out hidden, 4) == 0 && hidden != 0)
            return R.Empty;
        var builder = new System.Text.StringBuilder(128);
        GetClassName(h, builder, 128);
        string kind = builder.ToString();
        if (kind == "Progman" || kind == "WorkerW" || kind == "Shell_TrayWnd" ||
            kind == "Shell_SecondaryTrayWnd" || kind == "tooltips_class32")
            return R.Empty;
        NativeRect frame;
        if (GetFrame(h, 9, out frame, 16) != 0 && !GetWindowRect(h, out frame))
            return R.Empty;
        return frame.Value;
    }
    static List<R> WindowsOn(R desktop)
    {
        var windows = new List<R>();
        EnumWindows(
            (h, unused) =>
            {
                if ((GetWindowLong(h, -20) & 0x20) != 0)
                    return true;
                var clip = R.Intersect(desktop, BoundsOf(h));
                if (clip.Width >= 28 && clip.Height >= 20)
                    windows.Add(clip);
                return true;
            },
            IntPtr.Zero);
        return windows;
    }
    static bool Covers(R frame, R display)
    {
        return frame.Width > 0 && frame.Height > 0 && frame.Left <= display.Left + 1 &&
               frame.Right >= display.Right - 1 && frame.Top <= display.Top + 1 &&
               frame.Bottom >= display.Bottom - 1;
    }
    readonly DispatcherTimer observe = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
    readonly DispatcherTimer idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
    bool hiddenForFullScreen, dimmed;
    void WakeOrb()
    {
        WakeEdge();
        idle.Stop();
        if (dimmed)
        {
            dimmed = false;
            Glow(IsMouseOver);
        }
        if (Uses(Option.Fade) && !active && menu == null && !IsMouseOver && !hiddenForFullScreen)
            idle.Start();
    }
    void AttachBehavior()
    {
        observe.Tick += delegate
        {
            RefreshGames(false);
            WatchFullScreen();
        };
        idle.Tick += delegate
        {
            idle.Stop();
            if (!Uses(Option.Fade) || active || IsMouseOver || menu != null || IsMouseCaptured ||
                hiddenForFullScreen)
                return;
            dimmed = true;
            var target = Math.Max(.20, look.OpacityPercent * .0046);
            orb.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(240)));
        };
        Loaded += delegate
        {
            if (!observe.IsEnabled)
                observe.Start();
            WakeOrb();
        };
        Closed += delegate
        {
            observe.Stop();
            idle.Stop();
        };
    }
    [DllImport("user32")]
    static extern bool IsZoomed(IntPtr h);
    static bool IsFull(IntPtr h, R frame, R monitor)
    {
        return Covers(frame, monitor) && (!IsZoomed(h) || (GetWindowLong(h, -16) & 0x00C00000) != 0x00C00000);
    }
    static bool OnDisplay(R bounds, R monitor)
    {
        return bounds.Width > 0 && bounds.Height > 0 &&
               monitor.Contains(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
    }
    bool FullOnOtherDisplay(R display)
    {
        bool found = false;
        var self = H(this);
        EnumWindows(
            (h, param) =>
            {
                if (h == self || (GetWindowLong(h, -20) & 0xA0) != 0)
                    return true;
                var frame = BoundsOf(h);
                if (!OnDisplay(frame, display) && !Covers(frame, display))
                    return true;
                if (frame.Width < 120 || frame.Height < 90)
                    return true;
                found = IsFull(h, frame, display);
                return false;
            },
            IntPtr.Zero);
        return found;
    }
    void WatchFullScreen()
    {
        if (active || menu != null || IsMouseCaptured)
            return;
        bool hide = false;
        if (Uses(Option.Quiet))
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero)
                return;
            var monitor = F.Screen.FromPoint(
                new G.Point((int)((Left + Width * .5) * scale), (int)((Top + Height * .5) * scale)));
            var frame = BoundsOf(h);
            hide = IsFull(h, frame, monitor.Bounds);
            if (!hide && !OnDisplay(frame, monitor.Bounds) && F.Screen.AllScreens.Length > 1)
                hide = FullOnOtherDisplay(monitor.Bounds);
        }
        if (hide == hiddenForFullScreen)
            return;
        hiddenForFullScreen = hide;
        if (hide)
        {
            idle.Stop();
            Hide();
        }
        else
        {
            Show();
            WakeOrb();
        }
    }
}
