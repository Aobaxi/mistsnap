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
    partial class Shot
    {
        Skin t;
        R screenArea;
        Border bar, options, tag;
        StackPanel tools;
        Button[] choices = new Button[8];
        Button undo, redo, duplicateButton, doneButton;
        readonly Stack<UIElement> history = new Stack<UIElement>();
        readonly string[] names = { "调整选区", "矩形", "箭头", "画笔", "文字", "马赛克", "椭圆", "序号" };
        readonly string[] symbols = { "move", "rect", "arrow", "pen", "type", "pixel", "oval", "number" };
        readonly string[] keys = { "V", "R", "A", "P", "T", "M", "O", "N" };
        readonly int[] order = { 0, 1, 6, 2, 3, 4, 7, 5 };
        readonly string[] palette = { "#F4444A", "#FF9C24", "#FAD832", "#16BD78",
                                      "#2485FF", "#9657F3", "#191D25", "#FFFFFF" };
        int ci;
        int[] sizes = { 1, 1, 1, 1, 1, 1, 1, 1 };
        double Weight
        {
            get {
                return new double[] { 1.7, 3, 5.5 }[sizes[mode]];
            }
        }
        double FontPixels
        {
            get {
                return new double[] { 16, 21, 30 }[sizes[4]];
            }
        }
        double BlockSize
        {
            get {
                return new double[] { 7, 13, 23 }[sizes[5]];
            }
        }
        double MarkerSize
        {
            get {
                return new double[] { 20, 27, 35 }[sizes[7]];
            }
        }
        Point? custom;
        bool moving;
        Point grab;
        double bw, bh;
        Brush color;
        TextBlock status;
        public Shot(BitmapSource source, R screen, double scale, bool fast)
            : this(source, screen, scale, fast, Light())
        {
        }
        Shot(BitmapSource source, R screen, double scale, bool fast, bool light)
        {
            Base(this);
            src = source;
            k = scale;
            quick = fast;
            screenArea = screen;
            Left = screen.X / k;
            Top = screen.Y / k;
            Width = screen.Width / k;
            Height = screen.Height / k;
            t = new Skin(light, true);
            color = B(palette[ci]);
            Content = root;
            root.Background = Brushes.Black;
            root.Children.Add(paper);
            paper.Width = Width;
            paper.Height = Height;
            paper.Children.Add(
                new Image { Source = src, Width = Width, Height = Height, Stretch = Stretch.Fill });
            ink.Width = Width;
            ink.Height = Height;
            paper.Children.Add(ink);
            root.Children.Add(ui);
            status = Label("", Brushes.White, 12);
            tag = Tile(status, B("#EC242427"), 8, 10, 6);
            BuildTools();
            Select(0);
            Draw();
            MouseLeftButtonDown += Down;
            MouseMove += MoveMouse;
            MouseLeftButtonUp += Up;
            MouseRightButtonDown += (s, e) =>
            {
                if (busy || InTools() || op != 0 || moving)
                    return;
                if (edit != null)
                    Commit();
                else if (mode != 0)
                    Change(0);
                else if (box.Width > 0)
                    Reset();
                else
                    Close();
            };
            PreviewKeyDown += Keys;
            LostMouseCapture += delegate
            {
                if (op == 0 || IsMouseCaptured)
                    return;
                if (op == 18)
                    ink.Children.Remove(shape);
                box = old;
                op = 0;
                Draw();
            };
        }
        bool InTools()
        {
            return bar.IsMouseOver || (options != null && options.IsMouseOver);
        }
        void BuildTools()
        {
            tools = Row();
            var grip = new Grid { Width = 18, Height = 34, Cursor = Cursors.SizeAll,
                                  Background = Brushes.Transparent };
            var dots = new Canvas { Width = 8, Height = 14, IsHitTestVisible = false };
            for (int i = 0; i < 6; i++)
                Put(dots, new Ellipse { Width = 2.4, Height = 2.4, Fill = t.muted, Opacity = .72 },
                    (i % 2) * 5, (i / 2) * 5.5);
            grip.Children.Add(dots);
            Hint(grip, "拖动工具栏", "");
            grip.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                moving = true;
                grab = e.GetPosition(bar);
                grip.CaptureMouse();
            };
            grip.MouseMove += (s, e) =>
            {
                if (moving)
                {
                    var p = e.GetPosition(root);
                    custom = new Point(p.X - grab.X, p.Y - grab.Y);
                    Locate();
                    e.Handled = true;
                }
            };
            grip.MouseLeftButtonUp += (s, e) =>
            {
                moving = false;
                grip.ReleaseMouseCapture();
                e.Handled = true;
            };
            grip.LostMouseCapture += delegate
            {
                moving = false;
            };
            tools.Children.Add(grip);
            tools.Children.Add(Gap(2));
            foreach (int item in order)
            {
                int n = item;
                choices[n] = t.Btn(Icon(symbols[n], t.text), () => Change(n), names[n], keys[n], 32, 36);
                tools.Children.Add(choices[n]);
                if (n == 0)
                    tools.Children.Add(t.Rule(true));
            }
            tools.Children.Add(t.Rule(true));
            undo = Tool("undo", "撤销", "Ctrl + Z", Undo);
            redo = Tool("redo", "重做", "Ctrl + Y", Redo);
            tools.Children.Add(t.Rule(true));
            Tool("scroll", "滚动截图", "L", StartScroll);
            Tool("ocr", "识别并复制文字", "E", ReadSelection);
            Tool("pin", "贴到桌面", "F", Pin);
            Tool("save", "另存为 PNG", "Ctrl + S", Save);
            duplicateButton = Tool("copy", "完成并复制", "Ctrl + C", Copy);
            HookExportDrag();
            tools.Children.Add(t.Rule(true));
            Tool("close", "取消截图", "Esc", Close);
            doneButton = t.Btn(Icon("check", t.text, 19), Finish, "仅完成", "Enter", 32, 36);
            tools.Children.Add(doneButton);
            bar = t.Panel(tools, 15, 6);
            root.Children.Add(bar);
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            bw = bar.DesiredSize.Width;
            bh = bar.DesiredSize.Height;
            if (bw > Width - 16)
            {
                double z = (Width - 16) / bw;
                bar.LayoutTransform = new ScaleTransform(z, z);
                bw *= z;
                bh *= z;
            }
            State();
        }
        Button Tool(string glyph, string msg, string key, Action fn)
        {
            var b = t.Btn(Icon(glyph, t.text),
                          () =>
                          {
                              Commit();
                              Focus();
                              fn();
                          },
                          msg, key, 32, 36);
            tools.Children.Add(b);
            return b;
        }
        void State()
        {
            undo.IsEnabled = ink.Children.Count > 0;
            redo.IsEnabled = history.Count > 0 && edit == null;
        }
        void Select(int n)
        {
            mode = n;
            for (int i = 0; i < choices.Length; i++)
                t.Active(choices[i], i == mode && mode != 0);
            if (options != null)
            {
                root.Children.Remove(options);
                options = null;
            }
            if (n == 0)
                return;
            var row = Row(Gap(6), Label(names[n], t.text, 13, true), Gap(6), t.Rule(true));
            if (n != 5)
            {
                for (int j = 0; j < palette.Length; j++)
                {
                    int idx = j;
                    var dot = new Ellipse { Width = 15, Height = 15, Fill = B(palette[j]),
                                            Stroke = B("#33000000"), StrokeThickness = .8 };
                    var ring = new Grid { Width = 22, Height = 22 };
                    ring.Children.Add(dot);
                    if (ci == j)
                        ring.Children.Add(new Ellipse { Stroke = t.accent, StrokeThickness = 1.55 });
                    string c = new[] { "红色", "橙色", "黄色", "绿色", "蓝色", "紫色", "黑色", "白色" }[idx];
                    row.Children.Add(t.Btn(ring,
                                           () =>
                                           {
                                               ci = idx;
                                               color = B(palette[ci]);
                                               UpdateStyle();
                                           },
                                           c, "", 27, 30, null, 7));
                }
                row.Children.Add(t.Rule(true));
            }
            var sizeNames = n == 4 || n == 7 ? new[] { "小号", "中号", "大号" }
                            : n == 5         ? new[] { "细马赛克", "中马赛克", "粗马赛克" }
                                             : new[] { "细线", "中线", "粗线" };
            for (int j = 0; j < 3; j++)
            {
                int idx = j;
                bool on = sizes[n] == j;
                var tone = on ? t.accent : t.text;
                double d = 4 + j * 3;
                UIElement sample;
                if (n == 4 || n == 7)
                    sample = Label(n == 4 ? "A" : "1", tone, 12 + 3 * j, true);
                else if (n == 5)
                    sample = new Rectangle { Width = d + 3, Height = d + 3, Fill = tone, RadiusX = 1.4,
                                             RadiusY = 1.4 };
                else
                    sample = new Ellipse { Width = d, Height = d, Fill = tone };
                var size = t.Btn(sample,
                                 () =>
                                 {
                                     sizes[n] = idx;
                                     UpdateStyle();
                                 },
                                 sizeNames[j], "", 30, 30, null, 7);
                t.Active(size, on);
                row.Children.Add(size);
            }
            if (n == 5)
            {
                row.Children.Add(t.Rule(true));
                row.Children.Add(t.Btn(Row(Icon("mask", t.text, 16), Gap(6), Label("智能打码", t.text, 12)),
                                       ScanPrivacy, "查找手机号、长号码和邮箱", "D", 92, 30, null, 7));
            }
            options = t.Panel(row, 13, 5);
            root.Children.Add(options);
            options.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (options.DesiredSize.Width > Width - 16)
            {
                double z = (Width - 16) / options.DesiredSize.Width;
                options.LayoutTransform = new ScaleTransform(z, z);
            }
        }
        void UpdateStyle()
        {
            if (edit != null)
            {
                edit.Foreground = color;
                edit.FontSize = FontPixels;
                edit.Focus();
            }
            Select(mode);
            Draw();
            if (edit == null)
                Focus();
        }
        void Change(int n)
        {
            Commit();
            Select(n);
            Draw();
            if (options != null && options.IsVisible)
                Fade(options, 0, 1, 110);
            Focus();
        }
        void Reset()
        {
            op = 0;
            ReleaseMouseCapture();
            edit = null;
            ink.Children.Clear();
            history.Clear();
            box = new Rect();
            custom = null;
            Select(0);
            Draw();
        }
        public void Full(R r)
        {
            box = new Rect((r.Left - screenArea.Left) / k, (r.Top - screenArea.Top) / k, r.Width / k,
                           r.Height / k);
            custom = null;
            Draw();
        }
        Rect MonitorAt(Point p)
        {
            var point = new G.Point(screenArea.Left + (int)(Clamp(p.X, 0, Width - 1) * k),
                                    screenArea.Top + (int)(Clamp(p.Y, 0, Height - 1) * k));
            var monitor = F.Screen.FromPoint(point).Bounds;
            Rect bounds = new Rect((monitor.Left - screenArea.Left) / k, (monitor.Top - screenArea.Top) / k,
                                   monitor.Width / k, monitor.Height / k);
            bounds.Intersect(new Rect(0, 0, Width, Height));
            if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1)
                return new Rect(0, 0, Width, Height);
            return bounds;
        }
        void Locate()
        {
            var area =
                MonitorAt(custom.HasValue ? new Point(custom.Value.X + bw * .5, custom.Value.Y + bh * .5)
                                          : new Point(box.Right - 1, box.Bottom - 1));
            double x = box.Right - bw, y = box.Bottom + 11;
            bool below = true;
            // Reserve space for the style row to keep tools stable when possible.
            double reserve = bh + 52;
            if (!custom.HasValue && y + reserve + 6 > area.Bottom && box.Top > area.Top + reserve + 16)
            {
                y = box.Top - bh - 11;
                below = false;
            }
            if (custom.HasValue)
            {
                x = custom.Value.X;
                y = custom.Value.Y;
            }
            else if (below && y + bh + 6 > area.Bottom)
            {
                if (box.Top > area.Top + bh + 16)
                {
                    y = box.Top - bh - 11;
                    below = false;
                }
                else if (box.Right + bw + 18 < area.Right)
                {
                    x = box.Right + 11;
                    y = box.Top + 8;
                }
                else if (box.Left - bw - 18 > area.Left)
                {
                    x = box.Left - bw - 11;
                    y = box.Top + 8;
                }
                else
                    y = box.Bottom - bh - 12;
            }
            x = Clamp(x, area.Left + 6, area.Right - bw - 6);
            y = Clamp(y, area.Top + 6, area.Bottom - bh - 6);
            Put(root, bar, x, y);
            if (options == null)
                return;
            options.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double ow = options.DesiredSize.Width, oh = options.DesiredSize.Height;
            double ox =
                Clamp(x + (47 + Array.IndexOf(order, mode) * 32 + 13) * Math.Min(1, bw / 629) - ow * .5, x,
                      Math.Max(x, x + bw - ow));
            ox = Clamp(ox, area.Left + 6, area.Right - ow - 6);
            if (custom.HasValue)
                below = y + bh + oh + 14 < area.Bottom;
            if (below && y + bh + oh + 14 > area.Bottom)
                below = false;
            if (!below && y - oh - 14 < area.Top)
                below = true;
            double oy = below ? y + bh + 7 : y - oh - 7;
            Put(root, options, ox, Clamp(oy, area.Top + 6, area.Bottom - oh - 6));
        }
        void Draw()
        {
            State();
            ui.Children.Clear();
            bool has = box.Width > 0 && box.Height > 0;
            ink.Clip = new RectangleGeometry(box);
            bool suggestion = !has && op == 0 && pending.Width > 0;
            var hole = suggestion ? pending : box;
            ui.Children.Add(new System.Windows.Shapes.Path {
                Fill = B("#740B0B0C"),
                Data = new CombinedGeometry(GeometryCombineMode.Exclude,
                                            new RectangleGeometry(new Rect(0, 0, Width, Height)),
                                            new RectangleGeometry(hole))
            });
            var visible = has && op == 0 ? Visibility.Visible : Visibility.Hidden;
            bar.Visibility = visible;
            if (options != null)
                options.Visibility = visible;
            if (suggestion)
            {
                ShowWindowHint();
                return;
            }
            if (!has)
            {
                status.Text = (quick ? "松手复制   ·   Shift 标注" : "拖动框选") + WindowKeyHint +
                              "   ·   Ctrl + A 全屏   ·   Esc 退出";
                var cursor = F.Cursor.Position;
                var area = MonitorAt(new Point((cursor.X - screenArea.X) / k, (cursor.Y - screenArea.Y) / k));
                tag.Measure(new Size(double.PositiveInfinity, 80));
                Put(ui, tag, area.Left + (area.Width - tag.DesiredSize.Width) / 2, area.Top + 28);
                return;
            }
            // Use physical-pixel rails so the edge stays crisp at fractional DPI.
            double unit = 1 / k;
            Put(ui,
                new Rectangle { Width = box.Width + 2 * unit, Height = box.Height + 2 * unit,
                                Stroke = B("#A6000000"), StrokeThickness = unit, SnapsToDevicePixels = true },
                box.X - unit, box.Y - unit);
            Put(ui,
                new Rectangle { Width = box.Width, Height = box.Height, Stroke = B("#FAFFFFFF"),
                                StrokeThickness = unit, SnapsToDevicePixels = true },
                box.X, box.Y);
            if (mode == 0)
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j < 3; j++)
                        if (i != 1 || j != 1)
                            Put(ui,
                                new Ellipse { Width = 8, Height = 8, Fill = Brushes.White,
                                              Stroke = B("#D12A2A2E"), StrokeThickness = 1.15 },
                                box.X + i * box.Width / 2 - 4, box.Y + j * box.Height / 2 - 4);
            var p = Pixels(box);
            status.Text =
                p.Width + " × " + p.Height + (op == 0 && mode == 0 ? "    双击或 Ctrl + C 复制" : "");
            if (visible == Visibility.Visible)
                Locate();
            tag.Measure(new Size(double.PositiveInfinity, 80));
            double tx = Clamp(box.Left, 5, Width - tag.DesiredSize.Width - 5),
                   ty = box.Top >= 39 ? box.Top - tag.DesiredSize.Height - 8 : box.Top + 9;
            if (visible == Visibility.Visible && ty < Canvas.GetTop(bar) + bh + 4 &&
                ty + tag.DesiredSize.Height > Canvas.GetTop(bar) - 4 && tx < Canvas.GetLeft(bar) + bw &&
                tx + tag.DesiredSize.Width > Canvas.GetLeft(bar))
                ty = box.Top + 8;
            if (op != 0 || mode == 0)
                Put(ui, tag, tx, Clamp(ty, 5, Height - tag.DesiredSize.Height - 5));
        }
    }
}
