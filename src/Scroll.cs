using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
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

    partial class Shot
    {
        [DllImport("user32")]
        static extern IntPtr WindowFromPoint(G.Point point);
        [DllImport("user32")]
        static extern IntPtr GetAncestor(IntPtr window, uint flags);
        static IntPtr TopWindow(G.Point point)
        {
            var hwnd = WindowFromPoint(point);
            return hwnd == IntPtr.Zero ? IntPtr.Zero : GetAncestor(hwnd, 2);
        }
        static byte[] ScrollPixels(BitmapSource source)
        {
            var data = new byte[checked(source.PixelWidth * source.PixelHeight * 4)];
            source.CopyPixels(data, source.PixelWidth * 4, 0);
            // GDI captures are BGRX. Normalize the unused byte for PNG and matching.
            for (int i = 3; i < data.Length; i += 4)
                data[i] = 255;
            return data;
        }
        void StartScroll()
        {
            if (busy || op != 0 || moving || box.Width == 0)
                return;
            Commit();
            if (ink.Children.Count != 0)
            {
                Failure("请先撤销标注，再滚动截图");
                return;
            }
            var p = Pixels(box);
            if (p.Width < 96 || p.Height < 96 || (long)p.Width * p.Height > ScrollStitch.MaxPixels ||
                p.Height >= ScrollStitch.MaxHeight)
            {
                Failure("请框选至少 96 × 96 的单个内容区");
                return;
            }
            var area = new R(screenArea.X + p.X, screenArea.Y + p.Y, p.Width, p.Height);
            if (!F.Screen.FromRectangle(area).Bounds.Contains(area))
            {
                Failure("请在同一块屏幕内框选");
                return;
            }
            busy = true;
            try
            {
                var session = new ScrollSession(this, area);
                session.Begin();
            }
            catch (Exception ex)
            {
                Error(ex);
                busy = false;
                Show();
                Activate();
                Focus();
                Failure("长截图启动失败，请缩小范围重试");
            }
        }
        static bool IntersectsSelection(R selection, R obstacle)
        {
            return obstacle.Width > 0 && obstacle.Height > 0 && selection.IntersectsWith(obstacle);
        }
        static R StripSlot(R area, R display, int width, int height)
        {
            int x = Math.Max(display.Left, Math.Min(display.Right - width, area.Right - width));
            int y = Math.Max(display.Top, Math.Min(display.Bottom - height, area.Top));
            if (area.Bottom + height + 3 <= display.Bottom)
                return new R(x, area.Bottom + 3, width, height);
            if (area.Top - height - 3 >= display.Top)
                return new R(x, area.Top - height - 3, width, height);
            if (area.Right + width + 3 <= display.Right)
                return new R(area.Right + 3, y, width, height);
            if (area.Left - width - 3 >= display.Left)
                return new R(area.Left - width - 3, y, width, height);
            return new R(x, display.Bottom - height, width, height);
        }
        sealed class ScrollSession
        {
            readonly Shot editor;
            readonly Skin skin;
            readonly R area, display, slot;
            Window host;
            readonly DispatcherTimer timer =
                new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(330) };
            readonly bool manual;
            readonly double dpi;
            ScrollStitch stitch;
            IntPtr source;
            R sourceBounds;
            TextBlock head, hint;
            Button finish, append;
            bool sampling, closed, preview, reviewing, tailOK = true;
            byte[] last;
            DateTime lastActive;
            const double PanelWidth = 356, PanelHeight = 80;
            public ScrollSession(Shot editor, R area)
            {
                this.editor = editor;
                this.area = area;
                skin = editor.t;
                dpi = editor.k;
                display = F.Screen.FromRectangle(area).WorkingArea;
                slot = StripSlot(area, display, (int)Math.Ceiling(PanelWidth * dpi),
                                 (int)Math.Ceiling(PanelHeight * dpi));
                manual = area.IntersectsWith(slot);
            }
            void CreateHost()
            {
                host = new Window();
                Base(host);
                host.ShowActivated = false;
                host.Title = "浮光 · 滚动截图";
                host.SourceInitialized += delegate
                {
                    SetWindowLong(H(host), -20, GetWindowLong(H(host), -20) | 0x80);
                };
                host.Closed += delegate
                {
                    closed = true;
                    timer.Stop();
                    if (editor.busy)
                    {
                        editor.busy = false;
                        editor.Close();
                    }
                };
                editor.Closed += EditorClosed;
                host.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Escape)
                    {
                        e.Handled = true;
                        host.Close();
                    }
                    else if (!preview && !sampling && e.Key == Key.Enter &&
                             !(Keyboard.FocusedElement is Button))
                    {
                        e.Handled = true;
                        Review();
                    }
                };
                timer.Tick += async (s, e) =>
                {
                    if ((DateTime.UtcNow - lastActive).TotalMinutes >= 2)
                    {
                        timer.Stop();
                        hint.Text = "已暂停，点 ＋ 继续";
                        return;
                    }
                    if (!manual && !reviewing && area.Contains(F.Cursor.Position))
                        await Sample(false);
                };
            }
            void EditorClosed(object sender, EventArgs args)
            {
                timer.Stop();
                if (!closed)
                {
                    closed = true;
                    editor.busy = false;
                    host.Close();
                }
            }
            bool SameWindow()
            {
                if (source == IntPtr.Zero || !IsWindowVisible(source) || IsIconic(source) ||
                    BoundsOf(source) != sourceBounds)
                    return false;
                // Check all higher windows, including small notifications between the
                // sample points. If the source is not in the current Z order, fail closed.
                if (!sourceBounds.Contains(area))
                    return false;
                bool reached = false;
                EnumWindows(
                    (window, index) =>
                    {
                        if (window == source)
                        {
                            reached = true;
                            return false;
                        }
                        if (!IsWindowVisible(window) || IsIconic(window))
                            return true;
                        int hidden;
                        if (GetCloaked(window, 14, out hidden, 4) == 0 && hidden != 0)
                            return true;
                        NativeRect bounds;
                        if (GetFrame(window, 9, out bounds, 16) != 0 && !GetWindowRect(window, out bounds))
                            return false;
                        return !IntersectsSelection(area, bounds.Value);
                    },
                    IntPtr.Zero);
                if (!reached)
                    return false;
                int pad = 6;
                foreach (var point in new[] { new G.Point(area.Left + pad, area.Top + pad),
                                              new G.Point(area.Right - pad, area.Top + pad),
                                              new G.Point(area.Left + pad, area.Bottom - pad),
                                              new G.Point(area.Right - pad, area.Bottom - pad),
                                              new G.Point(area.Left + area.Width / 2,
                                                          area.Top + area.Height / 2) })
                    if (TopWindow(point) != source)
                        return false;
                return true;
            }
            public void Begin()
            {
                editor.Hide();
                DwmFlush();
                source = TopWindow(new G.Point(area.X + area.Width / 2, area.Y + area.Height / 2));
                sourceBounds = BoundsOf(source);
                if (sourceBounds.IsEmpty || !SameWindow())
                {
                    editor.busy = false;
                    editor.Show();
                    editor.Activate();
                    editor.Focus();
                    editor.Failure("请只框选一个窗口内的滚动区域");
                    return;
                }
                // Use exactly the pixels already visible in the frozen selection.
                last = ScrollPixels(new CroppedBitmap(editor.src, editor.Pixels(editor.box)));
                stitch = new ScrollStitch(area.Width, area.Height, last);
                try
                {
                    CreateHost();
                    ShowStrip();
                }
                catch
                {
                    editor.Closed -= EditorClosed;
                    editor.busy = false;
                    timer.Stop();
                    if (host != null && !closed)
                        host.Close();
                    throw;
                }
            }
            void ShowStrip()
            {
                preview = false;
                host.Width = PanelWidth;
                host.Height = PanelHeight;
                host.Left = slot.Left / dpi;
                host.Top = slot.Top / dpi;
                host.Content = Strip();
                host.Show();
                lastActive = DateTime.UtcNow;
                if (!manual)
                    timer.Start();
            }
#if TESTS
            public static Border SampleStrip(Skin theme, BitmapSource picture, byte[] pixels)
            {
                var shot = new Shot(picture, new R(0, 0, 900, 600), 1, false, theme.light);
                var sample = new ScrollSession(shot, new R(24, 24, 256, 208));
                sample.stitch = new ScrollStitch(256, 208, pixels);
                return sample.Strip();
            }
#endif
            public Border Strip()
            {
                var details = new StackPanel { Width = 175, VerticalAlignment = VerticalAlignment.Center };
                head = Label("", skin.text, 12, true);
                hint = Label("", skin.muted, 11);
                hint.TextTrimming = TextTrimming.CharacterEllipsis;
                hint.Margin = new Thickness(0, 2, 0, 0);
                details.Children.Add(head);
                details.Children.Add(hint);
                append = skin.Btn(Label("＋", skin.text, 16), async () => await Sample(true), "手动接一段",
                                  null, 30, 32, null, 8);
                finish = skin.Btn(Label("预览", skin.text, 12), Review, "检查并导出长图", "Enter", 46, 32,
                                  null, 8);
                var cancel = skin.Btn(Icon("close", skin.muted, 16), () => host.Close(), "结束滚动截图",
                                      "Esc", 30, 32, null, 8);
                var body = Row(Gap(4), Icon("scroll", skin.text, 17), Gap(7), details, skin.Rule(true),
                               append, finish, cancel, Gap(2));
                var card = skin.Panel(body, 13, 6);
                card.HorizontalAlignment = HorizontalAlignment.Center;
                card.VerticalAlignment = VerticalAlignment.Center;
                Update(null);
                return card;
            }
            void Update(string status)
            {
                head.Text =
                    "长截图   " + area.Width + " × " + stitch.Height + "   ·   " + stitch.Count + " 段";
                hint.Text = status ?? (manual ? "向下滚动一段，再点 ＋" : "在选区内缓慢向下滚动");
            }
            public static bool Similar(byte[] a, byte[] b)
            {
                if (a == null || b.Length != a.Length)
                    return false;
                // Sparse changes in a narrow text column must reach the stitcher, too.
                for (int i = 0; i < a.Length; i++)
                    if (a[i] != b[i])
                        return false;
                return true;
            }
            async Task Sample(bool explicitStep)
            {
                if (sampling || closed || preview)
                    return;
                sampling = true;
                append.IsEnabled = finish.IsEnabled = false;
                try
                {
                    if (explicitStep)
                    {
                        lastActive = DateTime.UtcNow;
                        if (!manual)
                            timer.Start();
                    }
                    // When there is no space beside the selection, only sample on demand.
                    if (manual)
                    {
                        host.Hide();
                        await Task.Delay(90);
                        if (closed)
                            return;
                        DwmFlush();
                    }
                    if (!SameWindow())
                    {
                        tailOK = false;
                        Update("选区被挡或移位，已暂停");
                        return;
                    }
                    var frame = ScrollPixels(Grab(area));
                    if (!SameWindow())
                    {
                        tailOK = false;
                        Update("窗口已变化，未加入这一段");
                        return;
                    }
                    if (Similar(last, frame))
                    {
                        if (explicitStep)
                            Update("画面未变，请再向下滚动");
                        return;
                    }
                    bool ok = await Task.Run(() => stitch.Append(frame));
                    last = frame;
                    tailOK = ok;
                    if (closed)
                        return;
                    if (ok)
                        lastActive = DateTime.UtcNow;
                    Update(ok ? (manual ? "继续滚动，再点 ＋" : "已拼接，可继续向下滚动") : stitch.Status);
                }
                catch (Exception)
                {
                    tailOK = false;
                    if (!closed)
                        Update("无法接入，请重试或预览");
                }
                finally
                {
                    sampling = false;
                    if (!closed)
                    {
                        if (manual && !host.IsVisible)
                            host.Show();
                        append.IsEnabled = finish.IsEnabled = true;
                    }
                }
            }
            async void Review()
            {
                if (sampling || closed || preview || reviewing)
                    return;
                timer.Stop();
                reviewing = true;
                try
                {
                    if (!manual)
                        await Sample(false);
                }
                finally
                {
                    reviewing = false;
                }
                if (closed)
                    return;
                preview = true;
                try
                {
                    var image = BitmapSource.Create(area.Width, stitch.Height, 96, 96, PixelFormats.Bgra32,
                                                    null, stitch.Export(), area.Width * 4);
                    image.Freeze();
                    double w = Math.Min(540, display.Width / dpi - 28),
                           h = Math.Min(690, display.Height / dpi - 28);
                    host.Width = w;
                    host.Height = h;
                    host.Left = (display.Left + display.Width * .5) / dpi - w * .5;
                    host.Top = (display.Top + display.Height * .5) / dpi - h * .5;
                    host.Content = BuildReview(image, w, h);
                    host.Activate();
                }
                catch (Exception)
                {
                    ShowStrip();
                    Update("图片过大，无法打开预览");
                }
            }
            public Border BuildReview(BitmapSource image, double w, double h)
            {
                var dock = new DockPanel();
                var label =
                    Label((tailOK ? "" : "末段未接入 · ") + image.PixelWidth + " × " + image.PixelHeight,
                          skin.text, 12, true);
                var copy = skin.Btn(Row(Icon("copy", skin.text, 15), Gap(5), Label("复制", skin.text, 12)),
                                    () =>
                                    {
                                        if (DirectCopy(image, ClipboardImage))
                                            host.Close();
                                        else
                                            label.Text = "复制失败";
                                    },
                                    "完成并复制", null, 64, 32);
                var save = skin.Btn(Icon("save", skin.text, 17),
                                    () =>
                                    {
                                        var d = new SaveFileDialog {
                                            Filter = "PNG 图片|*.png",
                                            FileName = "长截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss")
                                        };
                                        if (d.ShowDialog(host) != true)
                                            return;
                                        try
                                        {
                                            WritePng(d.FileName, image);
                                            Recent.Add(image);
                                            host.Close();
                                        }
                                        catch (Exception)
                                        {
                                            label.Text = "保存失败";
                                        }
                                    },
                                    "另存为 PNG", null, 33, 32);
                var tools =
                    Line(Row(skin.Btn(Icon("left", skin.text, 16), ShowStrip, "继续拼接", null, 28, 32),
                             Gap(5), label),
                         Row(save, copy, skin.Rule(true),
                             skin.Btn(Icon("close", skin.text, 16), () => host.Close(), "放弃长图", null, 30,
                                      32)));
                tools.Margin = new Thickness(0, 0, 0, 6);
                DockPanel.SetDock(tools, System.Windows.Controls.Dock.Top);
                dock.Children.Add(tools);
                var photo =
                    new Image { Source = image, Width = Math.Min(w - 78, image.PixelWidth / dpi),
                                Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
                RenderOptions.SetBitmapScalingMode(photo, BitmapScalingMode.HighQuality);
                var viewport =
                    new ScrollViewer { Content = photo,
                                       HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                                       VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                       Background = skin.sub, Padding = new Thickness(6) };
                dock.Children.Add(viewport);
                var card = skin.Panel(dock, 14, 9);
                card.Margin = new Thickness(13);
                return card;
            }
        }
    }
}
