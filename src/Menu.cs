using System;
using System.IO;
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
    Window menu;
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool Starting()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(RunPath)) return key != null &&
            key.GetValue("MistSnap91fa") != null;
    }
    void SetStarting(bool enable)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RunPath))
        {
            if (enable)
                key.SetValue("MistSnap91fa", "\"" + exe + "\"");
            else
                key.DeleteValue("MistSnap91fa", false);
        }
        if (Starting() != enable)
            throw new IOException();
    }
    const double MenuWidth = 194;
    const double MenuRow = 31;
    static Grid Line(FrameworkElement left, FrameworkElement right)
    {
        var row = new Grid { Margin = new Thickness(9, 0, 9, 0) };
        left.HorizontalAlignment = HorizontalAlignment.Left;
        right.HorizontalAlignment = HorizontalAlignment.Right;
        row.Children.Add(left);
        row.Children.Add(right);
        return row;
    }
    static Border Divider(Skin t)
    {
        return new Border { Height = 1, Background = t.line, Margin = new Thickness(9, 4, 9, 4) };
    }
    static StackPanel Caption(Skin t, string name, string title)
    {
        return Row(Icon(name, t.text, 16), Gap(9), Label(title, t.text, 12));
    }
    static FrameworkElement Switch(Skin t, bool on)
    {
        var rail = new Border { Width = 27, Height = 15, CornerRadius = new CornerRadius(8),
                                Background = on ? t.text : (t.light ? B("#C8CBD0") : B("#5E6064")) };
        rail.Child =
            new Ellipse { Width = 11, Height = 11, Fill = on && !t.light ? B("#232426") : Brushes.White,
                          Margin = new Thickness(2, 0, 2, 0),
                          HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        return rail;
    }
    static Button SwitchRow(Skin t, string glyph, string name, bool value, Action<bool> save,
                            string hint = null)
    {
        var title = Caption(t, glyph, name);
        var line = Line(title, Switch(t, value));
        var label = (TextBlock)title.Children[2];
        Button btn = null;
        btn = t.Btn(line, delegate {
            try
            {
                bool localOnly = false;
                try
                {
                    save(!value);
                }
                catch (SessionOnlyException err)
                {
                    Error(err);
                    localOnly = true;
                }
                value = !value;
                AutomationProperties.SetItemStatus(btn, value ? "开启" : "关闭");
                line.Children.RemoveAt(1);
                var track = Switch(t, value);
                track.HorizontalAlignment = HorizontalAlignment.Right;
                line.Children.Add(track);
                label.Text = localOnly ? "本次已关，未保存" : name;
                if (localOnly || hint != null)
                {
                    Hint(btn, localOnly ? "历史已清空，重启后可能恢复记录" : hint, "");
                    AutomationProperties.SetName(btn, name);
                }
                if (SystemParameters.ClientAreaAnimation)
                {
                    var knob = ((Border)track).Child;
                    var offset = new TranslateTransform();
                    knob.RenderTransform = offset;
                    offset.BeginAnimation(
                        TranslateTransform.XProperty,
                        new DoubleAnimation(value ? -12 : 12, 0, TimeSpan.FromMilliseconds(125)) {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        });
                }
            }
            catch (Exception err)
            {
                Error(err);
                label.Text = "设置未保存";
            }
        }, name, null, MenuWidth, MenuRow, null, 7);
        if (hint != null)
        {
            Hint(btn, hint, "");
            AutomationProperties.SetName(btn, name);
            ToolTipService.SetInitialShowDelay(btn, 760);
        }
        AutomationProperties.SetItemStatus(btn, value ? "开启" : "关闭");
        return btn;
    }
    Border MenuBody(Skin t, R monitor, bool startOn, Action<int, bool> launch, Action exit,
                    Action<bool> modeWriter = null, Action<bool> startWriter = null, Action appearance = null,
                    Action options = null, Action recent = null)
    {
        var col = new StackPanel { Width = MenuWidth };
        col.Children.Add(t.Btn(Line(Caption(t, "crop", "区域截图"),
                                    KeyNameLabel(shortcut.Direct ? "" : shortcut.MenuName, t.muted, 90)),
                               () => launch(0, false), "区域截图", null, MenuWidth, MenuRow, null, 7));
        col.Children.Add(t.Btn(
            Line(Caption(t, "screen", "截取整屏"),
                 KeyNameLabel(shortcut.Direct ? shortcut.MenuName : monitor.Width + " × " + monitor.Height,
                              t.muted, 90)),
            () => launch(0, true), "截取当前屏幕", null, MenuWidth, MenuRow, null, 7));
        var times = Row();
        foreach (int time in new[] { 3, 5, 10 })
        {
            int seconds = time;
            times.Children.Add(t.Btn(Label(time + "s", t.text, 12), () => launch(seconds, false),
                                     time + " 秒后框选", null, time == 10 ? 30 : 26, 24, null, 6));
            if (time != 10)
                times.Children.Add(new Border { Width = 1, Height = 10, Background = t.line,
                                                Margin = new Thickness(1, 0, 1, 0) });
        }
        var delay = Line(Caption(t, "clock", "延时截图"), times);
        delay.Margin = new Thickness(9, 0, 3, 0);
        delay.Height = MenuRow;
        col.Children.Add(delay);
        col.Children.Add(Divider(t));
        col.Children.Add(
            SwitchRow(t, "copy", "松手即复制", quick, modeWriter ?? SetQuick, "关闭后可先标注，再复制"));
        col.Children.Add(SwitchRow(t, "start", "登录时启动", startOn, startWriter ?? SetStarting));
        var more = Row(t.Btn(Line(Caption(t, "tune", "外观"), Icon("right", t.muted, 12)),
                             () =>
                             {
                                 if (appearance != null)
                                     appearance();
                             },
                             "外观", null, 96, MenuRow, null, 7),
                       new Border { Width = 1, Height = 13, Background = t.line }, Gap(1),
                       t.Btn(Line(Caption(t, "behavior", "交互"), Icon("right", t.muted, 12)),
                             () =>
                             {
                                 if (options != null)
                                     options();
                             },
                             "交互", null, 96, MenuRow, null, 7));
        col.Children.Add(more);
        if (Uses(Option.Recent))
            col.Children.Add(t.Btn(
                Line(Caption(t, "recent", "最近截图"), Row(Label(Recent.Items.Count.ToString(), t.muted, 11),
                                                           Gap(6), Icon("right", t.muted, 12))),
                () =>
                {
                    if (recent != null)
                        recent();
                },
                "最近截图", null, MenuWidth, MenuRow, null, 7));
        col.Children.Add(Divider(t));
        col.Children.Add(
            t.Btn(Line(Row(Icon("power", t.muted, 16), Gap(9), Label("退出 MistSnap", t.muted, 12)), Gap(1)),
                  exit, "退出 MistSnap", null, MenuWidth, MenuRow, null, 7));
        return t.Panel(col, 12, 5);
    }
    void SetQuick(bool value)
    {
        var old = quick;
        quick = value;
        try
        {
            Remember();
        }
        catch
        {
            quick = old;
            throw;
        }
    }
    void Dismiss()
    {
        var old = menu;
        menu = null;
        if (old != null)
            old.Close();
    }
    void Menu(G.Point? trayPoint = null)
    {
        if (menu != null)
        {
            Dismiss();
            return;
        }
        WakeOrb();
        var cursor = trayPoint ?? F.Cursor.Position;
        var monitor = F.Screen.FromPoint(cursor);
        var prior = GetForegroundWindow();
        var fly = menu = new Window();
        Base(fly);
        fly.SizeToContent = SizeToContent.WidthAndHeight;
        int styling = 0;
        Action<int> navigate = null;
        navigate = page =>
        {
            bool animate = page != styling || fly.Content == null;
            keyEditor = null;
            styling = page;
            var t = new Skin(Light(), true);
            Border body;
            if (page == 4)
                body = ShortcutPage(t, () => navigate(2));
            else if (page == 3)
                body = RecentPage(t, () => navigate(0), () => navigate(3),
                                  image =>
                                  {
                                      Shot.ClipboardImage(image);
                                      Dismiss();
                                      if (prior != IntPtr.Zero)
                                          SetForegroundWindow(prior);
                                  });
            else if (page == 2)
                body = BehaviorPage(t, () => navigate(0), SetOption, () => navigate(4), shortcut.MenuName);
            else if (page == 1)
                body = Styles(t, look, () => navigate(0), ApplyAppearance, () => navigate(1));
            else
                body = MenuBody(t, monitor.Bounds, Starting(),
                                (seconds, full) =>
                                {
                                    Dismiss();
                                    if (prior != IntPtr.Zero)
                                        SetForegroundWindow(prior);
                                    Capture(seconds, full ? (R?)monitor.Bounds : null, prior);
                                },
                                () =>
                                {
                                    Dismiss();
                                    Close();
                                },
                                null, null, () => navigate(1), () => navigate(2), () => navigate(3));
            body.Margin = new Thickness(14, 12, 14, 17);
            fly.Content = body;
            body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var s = body.DesiredSize;
            var work = monitor.WorkingArea;
            if (trayPoint.HasValue)
            {
                var position = TrayMenuPosition(cursor, work, s, scale);
                fly.Left = position.X;
                fly.Top = position.Y;
            }
            else
            {
                double right = Left + (page == 1 ? 64 : Width) - 6, left = Left - s.Width + 6;
                fly.Left = Clamp(right + s.Width <= work.Right / scale ? right : left, work.Left / scale,
                                 work.Right / scale - s.Width);
                fly.Top = Clamp(Top - 13, work.Top / scale, work.Bottom / scale - s.Height);
            }
            if (animate)
                Fade(body, 0, 1, 120);
        };
        navigate(0);
        fly.SourceInitialized += delegate
        {
            SetWindowLong(H(fly), -20, GetWindowLong(H(fly), -20) | 0x80);
        };
        fly.PreviewKeyDown += (sender, e) =>
        {
            if (keyEditor != null && keyEditor.Handle(e, false))
            {
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (e.IsRepeat)
                    return;
                if (styling == 4)
                    navigate(2);
                else if (styling != 0)
                    navigate(0);
                else
                    Dismiss();
            }
        };
        fly.PreviewKeyUp += (sender, e) =>
        {
            if (keyEditor != null && keyEditor.Handle(e, true))
                e.Handled = true;
        };
        fly.Deactivated += delegate
        {
            if (menu == fly)
                Dismiss();
        };
        fly.Closed += delegate
        {
            keyEditor = null;
            if (menu == fly)
                menu = null;
            WakeOrb();
        };
        fly.Show();
        if (trayPoint.HasValue)
            SetForegroundWindow(H(fly));
        fly.Activate();
    }
    DispatcherTimer countdown;
    void ClearCountdown()
    {
        if (countdown == null)
            return;
        countdown.Stop();
        countdown = null;
        TrayCountdown(0);
        Content = orb;
        ShortcutHint();
        active = false;
        WakeOrb();
    }
    void Delay(int seconds)
    {
        active = true;
        var theme = new Skin(Light());
        var label = Label(seconds.ToString(), Brushes.White, 17, true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var face = Tile(label, theme.main, 21);
        face.Width = face.Height = Math.Max(24, look.Size - 4);
        label.FontSize = Math.Min(17, (look.Size - 4) * .51);
        face.CornerRadius = new CornerRadius(look.Size / 2);
        face.HorizontalAlignment = HorizontalAlignment.Center;
        face.BorderBrush = B("#BBFFFFFF");
        face.BorderThickness = new Thickness(1);
        Content = face;
        ToolTip = "单击取消倒计时";
        TrayCountdown(seconds);
        countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        countdown.Tick += delegate
        {
            if (--seconds > 0)
            {
                label.Text = seconds.ToString();
                TrayCountdown(seconds);
                return;
            }
            ClearCountdown();
            Capture(0, null, GetForegroundWindow());
        };
        countdown.Start();
    }
    void Begin()
    {
        if (countdown != null)
        {
            ClearCountdown();
            return;
        }
        if (menu != null)
        {
            Dismiss();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Begin));
            return;
        }
        Capture(0, null, GetForegroundWindow());
    }
    void Capture(int delay, R? whole, IntPtr prior, bool immediate = false, bool keyboard = false)
    {
        if (active || IsMouseCaptured)
            return;
        if (delay > 0)
        {
            Delay(delay);
            return;
        }
        WakeOrb();
        active = true;
        previous = immediate ? IntPtr.Zero : prior;
        Hide();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(125) };
        t.Tick += delegate
        {
            t.Stop();
            if (!active)
                return;

            DwmFlush();
            if (keyboard && RefreshGames(true))
            {
                previous = IntPtr.Zero;
                Recover();
                return;
            }
            var r = immediate ? CurrentDisplay(prior) : F.SystemInformation.VirtualScreen;
            if (r.IsEmpty)
            {
                Recover();
                return;
            }
            var foreground = immediate || whole.HasValue ? R.Empty : CurrentFrame(prior);
            var src = Grab(r);
            if (keyboard && RefreshGames(false))
            {
                previous = IntPtr.Zero;
                Recover();
                return;
            }
            if (immediate)
            {
                if (CurrentDisplay(prior) != r)
                {
                    Recover();
                    return;
                }
                if (Shot.DirectCopy(src, Shot.ClipboardImage))
                {
                    Recover();
                    return;
                }
                whole = r;
            }
            else if (!foreground.IsEmpty && CurrentFrame(prior) != foreground)
                foreground = R.Empty;
            shot = new Shot(src, r, scale, quick);
            // Let the focused editor receive its own shortcuts, even when the
            // user's global capture key is also an editor shortcut such as Ctrl+C.
            var resumeKey = shortcut.PauseForEditor();
            shot.Closed += delegate
            {
                shot = null;
                if (!Dispatcher.HasShutdownStarted && H(this) != IntPtr.Zero)
                {
                    RefreshGames(true);
                    resumeKey();
                    ShortcutHint();
                }
                Recover();
            };
            if (whole.HasValue)
                shot.Full(whole.Value);
            else
            {
                shot.PrepareKeyboardWindow(foreground);
                shot.TryPrepare(WindowsOn);
            }
            shot.Show();
            SetForegroundWindow(H(shot));
            shot.Activate();
            shot.Focus();
            if (immediate)
                shot.ReportCopyFailure();
            else if (whole.HasValue && quick && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                shot.Copy();
        };
        t.Start();
    }
}
