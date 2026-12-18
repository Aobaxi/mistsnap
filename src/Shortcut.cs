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

    [DllImport("user32", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr window, int id);
    sealed class Binding
    {
        public readonly uint Mods, Vk;
        public Binding(uint mods, uint vk)
        {
            Mods = mods;
            Vk = vk;
        }
        public bool Same(Binding other)
        {
            return other != null && other.Mods == Mods && other.Vk == Vk;
        }
        public static uint ModBits(ModifierKeys m)
        {
            return ((m & ModifierKeys.Alt) != 0 ? 1u : 0u) | ((m & ModifierKeys.Control) != 0 ? 2u : 0u) |
                   ((m & ModifierKeys.Shift) != 0 ? 4u : 0u) | ((m & ModifierKeys.Windows) != 0 ? 8u : 0u);
        }
        public static bool Modifier(uint key)
        {
            return key == 16 || key == 17 || key == 18 || key == 91 || key == 92 ||
                   (key >= 160 && key <= 165);
        }
        public static string Prefix(uint mods)
        {
            var items = new List<string>();
            if ((mods & 2) != 0)
                items.Add("Ctrl");
            if ((mods & 1) != 0)
                items.Add("Alt");
            if ((mods & 4) != 0)
                items.Add("Shift");
            if ((mods & 8) != 0)
                items.Add("Win");
            return String.Join(" + ", items);
        }
        static string CaptionOf(uint vk)
        {
            if ((vk >= 48 && vk <= 57) || (vk >= 65 && vk <= 90))
                return ((char)vk).ToString();
            if (vk >= 112 && vk <= 135)
                return "F" + (vk - 111);
            if (vk >= 96 && vk <= 105)
                return "Num" + (vk - 96);
            switch (vk)
            {
            case 8:
                return "Backspace";
            case 9:
                return "Tab";
            case 13:
                return "Enter";
            case 19:
                return "Pause";
            case 20:
                return "CapsLock";
            case 32:
                return "Space";
            case 33:
                return "PgUp";
            case 34:
                return "PgDn";
            case 35:
                return "End";
            case 36:
                return "Home";
            case 37:
                return "←";
            case 38:
                return "↑";
            case 39:
                return "→";
            case 40:
                return "↓";
            case 44:
                return "PrtSc";
            case 45:
                return "Ins";
            case 46:
                return "Del";
            case 106:
                return "Num*";
            case 107:
                return "Num+";
            case 109:
                return "Num-";
            case 110:
                return "Num.";
            case 111:
                return "Num/";
            case 144:
                return "NumLock";
            case 145:
                return "ScrollLock";
            case 186:
                return ";";
            case 187:
                return "=";
            case 188:
                return ",";
            case 189:
                return "-";
            case 190:
                return ".";
            case 191:
                return "/";
            case 192:
                return "\u0060";
            case 219:
                return "[";
            case 220:
                return "\\";
            case 221:
                return "]";
            case 222:
                return "'";
            default:
                return "";
            }
        }
        public string Name
        {
            get {
                return (Mods == 0 ? "" : Prefix(Mods) + " + ") + CaptionOf(Vk);
            }
        }
        public bool Valid
        {
            get {
                return Mods < 16 && CaptionOf(Vk).Length > 0 &&
                       !(Mods == 0 && (Vk == 9 || Vk == 13 || Vk == 32));
            }
        }
        public bool TypingKey
        {
            get {
                return ((Mods & 11) == 0 && (Vk < 112 || Vk >= 186) && Vk != 44 && Vk != 19 && Vk != 45) ||
                       (Mods == 2 && (Vk == 65 || Vk == 67 || Vk == 86 || Vk == 88 || Vk == 90 || Vk == 83 ||
                                      Vk == 87 || Vk == 70));
            }
        }
    }
    static readonly Binding StandardKey = new Binding(3, 0x53);
    static string KeyPath
    {
        get {
            return IO.Combine(home, "shortcut.ini");
        }
    }
    static string KeyConfig(Binding key, bool copy)
    {
        return "v2|" + key.Mods + "|" + key.Vk + "|" + (copy ? "1" : "0");
    }
    static Binding ReadBinding(string config, out bool copy)
    {
        copy = false;
        string[] fields = (config ?? "").Split('|');
        if (fields[fields.Length - 1] != "0" && fields[fields.Length - 1] != "1")
            return StandardKey;
        Binding key = null;
        uint mods, vk;
        if (fields.Length == 4 && fields[0] == "v2" && uint.TryParse(fields[1], out mods) &&
            uint.TryParse(fields[2], out vk))
            key = new Binding(mods, vk);
        else if (fields.Length == 2)
        {
            // Existing installations used display labels as the stored identifiers.
            switch (fields[0])
            {
            case "Ctrl+Alt+S":
                key = StandardKey;
                break;
            case "Alt+A":
                key = new Binding(1, 65);
                break;
            case "F8":
                key = new Binding(0, 119);
                break;
            case "F9":
                key = new Binding(0, 120);
                break;
            case "PrtSc":
                key = new Binding(0, 44);
                break;
            }
        }
        if (key == null || !key.Valid)
            return StandardKey;
        copy = fields[fields.Length - 1] == "1";
        return key;
    }
    static void SaveKey(string path, string data)
    {
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, data);
            if (File.ReadAllText(tmp) != data)
                throw new IOException();
            if (File.Exists(path))
                File.Replace(tmp, path, path + ".bak");
            else
                File.Move(tmp, path);
            if (File.ReadAllText(path) != data)
                throw new IOException();
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
    }
    sealed class ShortcutState
    {
        public Binding Current = StandardKey;
        public int Id;
        public bool Direct;
        public bool Live
        {
            get {
                return Id != 0;
            }
        }
        bool editing, restore;
        public bool Gaming { get; private set; }
        public bool Waiting
        {
            get {
                return restore && !Gaming && !editing && !Live;
            }
        }
        public string Name
        {
            get {
                return Live || Gaming || restore ? Current.Name : "未绑定";
            }
        }
        public bool Releasing
        {
            get {
                return Gaming && Live;
            }
        }
        public string MenuName
        {
            get {
                return Releasing ? "正在暂停" : Gaming ? "游戏中暂停" : Waiting ? "等待恢复" : Name;
            }
        }
        public string Notice = "";
        public Func<int, Binding, bool> Claim;
        public Func<int, bool> Release;
        public Action<string> Save;
        public void Start(string config, bool playing = false)
        {
            bool direct;
            var key = ReadBinding(config, out direct);
            Notice = "";
            Gaming = playing;
            editing = false;
            restore = playing;
            if (playing)
            {
                Current = key;
                Direct = direct;
                Id = 0;
                return;
            }
            if (Claim(91, key))
            {
                Id = 91;
                Current = key;
                Direct = direct;
                return;
            }
            Direct = false;
            if (!key.Same(StandardKey) && Claim(91, StandardKey))
            {
                Id = 91;
                Current = StandardKey;
                Notice = "原快捷键不可用，暂用默认键";
            }
            else
            {
                Id = 0;
                Current = key;
                Notice = "快捷键不可用，请重新设置";
            }
        }
        public bool Choose(Binding key, bool direct)
        {
            if (Gaming || editing)
            {
                Notice = "快捷键已暂停";
                return false;
            }
            if (key == null || !key.Valid)
            {
                Notice = "请换一个快捷键";
                return false;
            }
            int old = Id, next = Id;
            if (!Live || !Current.Same(key))
            {
                next = old == 91 ? 92 : 91;
                if (!Claim(next, key))
                {
                    Notice = "快捷键已占用或不可用";
                    return false;
                }
            }
            try
            {
                Save(KeyConfig(key, direct));
            }
            catch (Exception)
            {
                if (next != old)
                    Release(next);
                Notice = "设置未保存，请重试";
                return false;
            }
            Current = key;
            Id = next;
            Direct = direct;
            Notice = "";
            restore = false;
            if (old != 0 && old != next)
                Release(old);
            return true;
        }
        public void Stop()
        {
            if (Live && Release(Id))
                Id = 0;
        }
        void Suspend()
        {
            if (!Live)
                return;
            Stop();
            restore = !Live;
        }
        public bool TryResume()
        {
            if (!Waiting)
                return false;
            if (!Claim(91, Current))
            {
                Notice = "原快捷键被占用，正在重试";
                return false;
            }
            Id = 91;
            restore = false;
            Notice = "";
            return true;
        }
        public bool SetGaming(bool playing)
        {
            if (Gaming == playing)
            {
                if (!Releasing)
                    return false;
                Suspend();
                return !Live;
            }
            Gaming = playing;
            if (playing)
                Suspend();
            else
                TryResume();
            return true;
        }
        public Action PauseForEditor()
        {
            editing = true;
            Suspend();
            return () =>
            {
                editing = false;
                TryResume();
            };
        }
        public bool Accepts(int id, long data)
        {
            return !Gaming && !editing && Live && id == Id && ((data >> 16) & 0xffff) == Current.Vk &&
                   (data & 15) == Current.Mods;
        }
    }
    readonly ShortcutState shortcut = new ShortcutState();
    void AttachShortcut()
    {
        var h = H(this);
        shortcut.Claim = (id, key) => RegisterHotKey(h, id, 0x4000u | key.Mods, key.Vk);
        shortcut.Release = id => UnregisterHotKey(h, id) || Marshal.GetLastWin32Error() == 1419;
        shortcut.Save = cfg => SaveKey(KeyPath, cfg);
        string saved = "";
        try
        {
            if (File.Exists(KeyPath))
                saved = File.ReadAllText(KeyPath).Trim();
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        shortcut.Start(saved, StartWatchingGames());
        ShortcutHint();
        Closed += delegate
        {
            StopWatchingGames();
            shortcut.Stop();
        };
    }
    void ShortcutHint()
    {
        string mode = shortcut.Gaming    ? shortcut.MenuName
                      : shortcut.Waiting ? "等待恢复"
                      : shortcut.Direct  ? "整屏复制"
                                         : "区域截图";
        Title = "浮光 · " + mode + " · " + shortcut.Name;
        Hint(this,
             shortcut.Releasing ? "正在暂停快捷键"
             : shortcut.Gaming  ? "游戏中，快捷键已暂停"
             : shortcut.Waiting ? "原快捷键被占用，正在重试"
             : shortcut.Live    ? mode
                                : "右键 → 交互，设置快捷键",
             shortcut.Live ? shortcut.Name : "");
        ToolTipService.SetInitialShowDelay(this, 720);
    }
    void KeyboardCapture()
    {
        if (RefreshGames(true) || !shortcut.Live)
            return;
        if (countdown != null)
        {
            ClearCountdown();
            return;
        }
        if (active || IsMouseCaptured)
            return;
        if (menu != null)
        {
            Dismiss();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(KeyboardCapture));
            return;
        }
        var prior = GetForegroundWindow();
        if (!shortcut.Direct)
        {
            Capture(0, null, prior, false, true);
            return;
        }
        if (prior == IntPtr.Zero || prior == H(this))
            return;
        Capture(0, null, prior, true, true);
    }
    static bool SameForeground(IntPtr prior, IntPtr current)
    {
        return prior != IntPtr.Zero && prior == current && IsWindowVisible(prior) && !IsIconic(prior);
    }
    static R CurrentDisplay(IntPtr prior)
    {
        if (!SameForeground(prior, GetForegroundWindow()))
            return R.Empty;
        return F.Screen.FromHandle(prior).Bounds;
    }
    static R CurrentFrame(IntPtr prior)
    {
        try
        {
            return SameForeground(prior, GetForegroundWindow()) ? BoundsOf(prior) : R.Empty;
        }
        catch (Exception)
        {
            return R.Empty;
        }
    }
    static TextBlock KeyNameLabel(string name, Brush color, double width)
    {
        var label = Label(name, color, 11);
        label.MaxWidth = width;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Measure(new Size(double.PositiveInfinity, 30));
        if (label.DesiredSize.Width >= width - 1)
            label.Text = name.Replace(" + ", "+");
        if (label.Text.Length > 14)
            label.ToolTip = name;
        return label;
    }
    sealed class KeyEditor
    {
        readonly Mist owner;
        readonly Skin t;
        readonly TextBlock info;
        readonly StackPanel caps;
        readonly Grid actions;
        readonly StackPanel editRow;
        readonly Button direct;
        readonly Button commit;
        readonly Button reset;
        public readonly Button Field;
        public readonly Border Panel;
        public Binding Pending;
        public bool Editing;
        public KeyEditor(Mist app, Skin skin, Action back)
        {
            owner = app;
            t = skin;
            var state = owner.shortcut;
            var col = new StackPanel { Width = MenuWidth };
            reset = t.Btn(Label("恢复默认", t.muted, 11), () => Preview(StandardKey), "恢复 Ctrl + Alt + S",
                          null, 62, 26, null, 7);
            var header = Line(Row(t.Btn(Icon("left", t.text, 16), back, "返回交互", null, 28, 28), Gap(2),
                                  Label("截图快捷键", t.text, 12)),
                              reset);
            header.Margin = new Thickness(0, 0, 2, 0);
            col.Children.Add(header);
            col.Children.Add(Divider(t));
            caps = Row();
            caps.HorizontalAlignment = HorizontalAlignment.Center;
            var box = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                                    Width = 164, Height = 29, Child = caps };
            Field = t.Btn(box, Begin, "点击录入快捷键", null, 178, 42, t.sub, 9);
            Field.Margin = new Thickness(8, 5, 8, 0);
            col.Children.Add(Field);
            info = Label("", t.muted, 11);
            info.HorizontalAlignment = HorizontalAlignment.Center;
            col.Children.Add(new Border { Child = info, Height = 28 });
            col.Children.Add(Divider(t));
            direct = SwitchRow(t, "screen", "整屏直接复制", state.Direct,
                               v =>
                               {
                                   if (!state.Choose(state.Current, v))
                                   {
                                       Refresh();
                                       throw new IOException("Shortcut unavailable");
                                   }
                                   owner.ShortcutHint();
                                   Refresh();
                               },
                               "只影响快捷键，复制前台窗口所在的屏幕");
            commit = t.Btn(Row(Icon("check", t.text, 15), Gap(4), Label("保存", t.text, 12)), Apply,
                           "保存快捷键", "Enter", 94, 30, null, 7);
            editRow = Row(t.Btn(Label("取消", t.muted, 12), Cancel, "取消更改", "Esc", 94, 30, null, 7),
                          Gap(6), commit);
            actions = new Grid { Height = MenuRow };
            actions.Children.Add(direct);
            actions.Children.Add(editRow);
            col.Children.Add(actions);
            Panel = t.Panel(col, 12, 5);
            Refresh();
        }
        public void Refresh()
        {
            var state = owner.shortcut;
            if (state.Gaming)
            {
                Editing = false;
                Pending = null;
            }
            Field.IsEnabled = !state.Gaming;
            Field.Opacity = state.Gaming ? .72 : 1;
            editRow.Visibility = Editing ? Visibility.Visible : Visibility.Collapsed;
            direct.Visibility = Editing ? Visibility.Collapsed : Visibility.Visible;
            direct.IsEnabled = state.Live;
            commit.IsEnabled = Pending != null;
            commit.Opacity = Pending == null ? .35 : 1;
            reset.IsEnabled = !state.Gaming && (Editing || !state.Live || !state.Current.Same(StandardKey));
            reset.Opacity = reset.IsEnabled ? 1 : .44;
            string label = Editing ? (Pending == null ? "请按下快捷键" : Pending.Name) : state.Name;
            Show(label);
            AutomationProperties.SetName(Field, (Editing ? "录入快捷键，" : "修改快捷键，") + label);
            info.Text = state.Releasing ? "正在暂停快捷键"
                        : state.Gaming  ? "游戏中暂停，退出后恢复"
                        : Editing       ? (Pending == null     ? "按 Esc 取消"
                                           : Pending.TypingKey ? "会占用常用按键，请确认"
                                                               : "按 Enter 保存 · Esc 取消")
                                        : (state.Notice != "" ? state.Notice : "点击上方修改快捷键");
        }
        void Show(string text)
        {
            caps.Children.Clear();
            if (!Editing)
            {
                caps.Children.Add(Icon("keyboard", t.muted, 16));
                caps.Children.Add(Gap(8));
            }
            if (Editing && Pending == null && text == "请按下快捷键")
            {
                caps.Children.Add(Label(text, t.text, 12));
                return;
            }
            foreach (string part in text.Split(new[] { " + " }, StringSplitOptions.None))
            {
                if (caps.Children.Count > (Editing ? 0 : 2))
                    caps.Children.Add(Label(" + ", t.muted, 11));
                var key = Tile(Label(part, t.text, 12, true), t.panel, 5, 6, 2);
                key.BorderBrush = t.line;
                key.BorderThickness = new Thickness(1);
                caps.Children.Add(key);
            }
        }
        public void Begin()
        {
            Pending = null;
            Editing = true;
            Refresh();
            Field.Focus();
        }
        public void Preview(Binding key)
        {
            Editing = true;
            Pending = key;
            Refresh();
            Field.Focus();
        }
        public void Cancel()
        {
            Editing = false;
            Pending = null;
            Refresh();
            Field.Focus();
        }
        public void Apply()
        {
            if (!Editing || Pending == null)
                return;
            string previous = owner.shortcut.Notice;
            if (!owner.shortcut.Choose(Pending, owner.shortcut.Direct))
            {
                info.Text = owner.shortcut.Notice;
                owner.shortcut.Notice = previous;
                Field.Focus();
                return;
            }
            owner.ShortcutHint();
            Cancel();
        }
        public void Input(uint mods, uint vk, bool up, bool repeat)
        {
            if (!Editing || repeat)
                return;
            if (Binding.Modifier(vk))
            {
                if (!up && Pending != null)
                {
                    Pending = null;
                    Refresh();
                }
                if (Pending == null)
                    Show(mods == 0 ? "请按下快捷键" : Binding.Prefix(mods));
                return;
            }
            // Print Screen may generate only a key-up message on Windows.
            if (up && (vk != 44 || (Pending != null && Pending.Vk == 44)))
                return;
            if (vk == 27)
            {
                Cancel();
                return;
            }
            if (vk == 13 && mods == 0)
            {
                Apply();
                return;
            }
            var binding = new Binding(mods, vk);
            if (!binding.Valid)
            {
                Pending = null;
                Refresh();
                info.Text = "请换一个键，或加上组合键";
                return;
            }
            Preview(binding);
        }
        public bool Handle(KeyEventArgs e, bool up)
        {
            if (!Editing)
                return false;
            Key key = e.Key == Key.System         ? e.SystemKey
                      : e.Key == Key.ImeProcessed ? e.ImeProcessedKey
                                                  : e.Key;
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            Input(Binding.ModBits(Keyboard.Modifiers), vk, up, e.IsRepeat);
            return true;
        }
    }
    KeyEditor keyEditor;
    bool CaptureOwnShortcut()
    {
        if (keyEditor == null || !keyEditor.Editing)
            return false;
        keyEditor.Preview(shortcut.Current);
        return true;
    }
    Border ShortcutPage(Skin t, Action back)
    {
        keyEditor = new KeyEditor(this, t, back);
        return keyEditor.Panel;
    }
    partial class Shot
    {
        public static bool DirectCopy(BitmapSource image, Action<BitmapSource> send)
        {
            if (!TryClipboard(image, send))
                return false;
            Recent.Add(image);
            return true;
        }
        public void ReportCopyFailure()
        {
            Failure("复制失败，请重试或保存");
        }
        R keyboardWindow;
        string WindowKeyHint
        {
            get {
                return keyboardWindow.Width > 1 && keyboardWindow.Height > 1 ? "   ·   空格选前台窗口" : "";
            }
        }
        public void PrepareKeyboardWindow(R bounds)
        {
            keyboardWindow = R.Intersect(screenArea, bounds);
            Draw();
        }
        bool SelectKeyboardWindow()
        {
            if (box.Width > 0 || busy || op != 0 || moving || keyboardWindow.Width < 2 ||
                keyboardWindow.Height < 2)
                return false;
            Full(keyboardWindow);
            return true;
        }
    }
}
