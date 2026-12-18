using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using F = System.Windows.Forms;
using G = System.Drawing;
using R = System.Drawing.Rectangle;
using IO = System.IO.Path;
using Microsoft.Win32;

partial class Mist : Window
{
    [DllImport("user32")]
    static extern bool SetProcessDPIAware();
    [DllImport("dwmapi")]
    static extern int DwmFlush();
    [DllImport("user32")]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint key);
    [DllImport("user32")]
    static extern bool SetWindowPos(IntPtr h, IntPtr z, int x, int y, int w, int t, uint flags);
    [DllImport("user32")]
    static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32")]
    static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32")]
    static extern int SetWindowLong(IntPtr h, int idx, int value);
    static string home = AppDomain.CurrentDomain.BaseDirectory;
    static string cfg = IO.Combine(home, "position.ini");
    static string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
    static Brush B(string s)
    {
        return (Brush) new BrushConverter().ConvertFromString(s);
    }
    static bool Light()
    {
        if (look.Theme != 0)
            return look.Theme == 1;
        return Convert.ToInt32(Registry.GetValue(
                   @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                   "AppsUseLightTheme", 1)) != 0;
    }
    static IntPtr H(Window w)
    {
        return new WindowInteropHelper(w).Handle;
    }
    static void Silent(Window w)
    {
        var h = H(w);
        SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000080);
    }
    static void Base(Window w)
    {
        w.WindowStyle = WindowStyle.None;
        w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false;
        w.AllowsTransparency = true;
        w.Background = Brushes.Transparent;
        w.Topmost = true;
        w.FontFamily = new FontFamily("Microsoft YaHei UI");
        w.UseLayoutRounding = true;
    }
    static void Error(Exception e)
    {
        try
        {
            File.WriteAllText(IO.Combine(home, "last-error.txt"), e.GetType().Name + " " + e.HResult);
        }
        catch
        {
        }
    }
    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
#if TESTS
        if (args.Length > 0 && args[0] == "--test")
        {
            Test();
            return;
        }
        return;
#else
        bool first;
        using (var mutex = new System.Threading.Mutex(true, "Local\\MistSnap91fa", out first))
        {
            if (!first)
                return;
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            DragExport.Sweep();
            behavior = ReadOptions(OptionFile);
            look = Look.Load(preferences);
            var main = new Mist();
            app.DispatcherUnhandledException += (s, e) =>
            {
                Error(e.Exception);
                e.Handled = true;
                main.Recover();
            };
            app.Exit += delegate
            {
                DragExport.Clean();
            };
            app.Run(main);
        }
#endif
    }
    double scale = 1;
    bool quick, drag, active;
    G.Point origin;
    R start;
    IntPtr previous;
    Grid orb;
    Shot shot;
    static Color Tint(string value)
    {
        return (Color)ColorConverter.ConvertFromString(value);
    }
    static LinearGradientBrush Glaze(double angle, params string[] stops)
    {
        var brush = new LinearGradientBrush {
            StartPoint = new Point(.5 - .5 * Math.Cos(angle), .5 - .5 * Math.Sin(angle)),
            EndPoint = new Point(.5 + .5 * Math.Cos(angle), .5 + .5 * Math.Sin(angle))
        };
        for (int i = 0; i < stops.Length; i++)
            brush.GradientStops.Add(new GradientStop(Tint(stops[i]), (double)i / (stops.Length - 1)));
        brush.Freeze();
        return brush;
    }
    static System.Windows.Media.Effects.DropShadowEffect Shade(double radius, double depth, double opacity)
    {
        return new System.Windows.Media.Effects.DropShadowEffect { Color = Tint("#12263D"),
                                                                   BlurRadius = radius, ShadowDepth = depth,
                                                                   Direction = 276, Opacity = opacity };
    }
    static ImageBrush Frost()
    {
        // Fixed translucent grain. No desktop sampling or background capture.
        const int n = 64;
        var rng = new Random(8241);
        var pixels = new byte[n * n * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte v = (byte)(rng.Next(2) == 0 ? 255 : 24);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = v;
            pixels[i + 3] = (byte)rng.Next(v > 24 ? 18 : 10);
        }
        var brush =
            new ImageBrush(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, pixels, n * 4));
        brush.Freeze();
        return brush;
    }
    static Grid Finder(bool white, bool solid, Brush ink)
    {
        var group = new Grid { Width = 24, Height = 24, RenderTransformOrigin = new Point(.5, .5),
                               RenderTransform = new ScaleTransform(1, 1) };
        var outline = Geometry.Parse("M 8.45 3.35 H 6.9 Q 2.6 3.35 2.6 7.65 V 9.15 M 15.55 3.35 H 17.1 Q " +
                                     "21.4 3.35 21.4 7.65 V 9.15 M 2.6 14.85 V 16.35 Q 2.6 20.65 6.9 20.65 " +
                                     "H 8.45 M 15.55 20.65 H 17.1 Q 21.4 20.65 21.4 16.35 V 14.85");
        outline.Freeze();
        Brush edge = B(white ? "#DD13202F" : "#F2FFFFFF");
        if (!solid)
            group.Children.Add(new System.Windows.Shapes.Path {
                Data = outline, Stroke = edge, StrokeThickness = 3.7, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, Width = 24, Height = 24
            });
        group.Children.Add(new System.Windows.Shapes.Path { Data = outline, Stroke = ink, StrokeThickness = 2,
                                                            StrokeStartLineCap = PenLineCap.Round,
                                                            StrokeEndLineCap = PenLineCap.Round, Width = 24,
                                                            Height = 24 });
        return group;
    }
    static Grid DefaultLens(Look style)
    {
        var face = new Grid { Width = 42, Height = 42, UseLayoutRounding = false,
                              Opacity = style.OpacityPercent / 100.0 };
        // Keep the centre translucent and put the bevel on the outer 3 logical pixels.
        face.Children.Add(new Ellipse { Margin = new Thickness(1.8), Stroke = B("#59334454"),
                                        StrokeThickness = .85, Effect = Shade(3.3, 1.3, .68) });
        face.Children.Add(
            new Ellipse { Margin = new Thickness(2.35),
                          Fill = Glaze(1.19, "#A3FFFFFF", "#4EFAFDFF", "#27F1F7FC", "#2BE2EFF7", "#78FFFFFF"),
                          Stroke =
                              Glaze(1.05, "#FCFFFFFF", "#C6FFFFFF", "#31FFFFFF", "#82FFFFFF", "#FFFFFFFF"),
                          StrokeThickness = 1.15 });
        var inner =
            new RadialGradientBrush { Center = new Point(.53, .48), GradientOrigin = new Point(.53, .48),
                                      RadiusX = .52, RadiusY = .52 };
        inner.GradientStops.Add(new GradientStop(Tint("#27FFFFFF"), 0));
        inner.GradientStops.Add(new GradientStop(Tint("#10FFFFFF"), .72));
        inner.GradientStops.Add(new GradientStop(Tint("#246C8FA8"), .92));
        inner.GradientStops.Add(new GradientStop(Tint("#4BFFFFFF"), 1));
        face.Children.Add(new Ellipse { Margin = new Thickness(3.3), Fill = inner });
        face.Children.Add(new Ellipse { Margin = new Thickness(3.5), Fill = Frost(), Opacity = .55 });
        var sheen = Geometry.Parse("M 5.5,16.7 C 7.7,8.6 14,5.2 20.6,4.9 M 29.7,34.7 Q 34.8,31.8 36.4,26.4");
        face.Children.Add(
            new System.Windows.Shapes.Path { Data = sheen, Width = 42, Height = 42,
                                             Stroke = Glaze(1.29, "#E8FFFFFF", "#44FFFFFF", "#96FFFFFF"),
                                             StrokeStartLineCap = PenLineCap.Round,
                                             StrokeEndLineCap = PenLineCap.Round, StrokeThickness = 1.05 });
        var ink = Swatch(0);
        var finder = Finder(false, false, ink);
        face.Children.Add(finder);
        face.Tag = finder.RenderTransform;
        face.Children.Add(new Ellipse { Width = 7.4, Height = 7.4, Fill = B("#F6FFFFFF") });
        face.Children.Add(new Ellipse { Width = 5.65, Height = 5.65, Fill = ink });
        if (style.Size != 42)
            face.LayoutTransform = new ScaleTransform(style.Size / 42.0, style.Size / 42.0);
        face.RenderTransformOrigin = new Point(.5, .5);
        face.RenderTransform = new ScaleTransform(1, 1);
        return face;
    }
    static Grid Lens(Look style)
    {
        if (style.Symbol == 0 && style.Finish == 0 && style.Hue == 0)
            return DefaultLens(style);
        var face = new Grid { Width = 42, Height = 42, UseLayoutRounding = false,
                              Opacity = style.OpacityPercent / 100.0 };
        // Keep shadows on the edge and on the glyph, leaving the centre clear.
        face.Children.Add(new Ellipse { Margin = new Thickness(1.9), Stroke = B("#65344968"),
                                        StrokeThickness = .85, Effect = Shade(3.7, 1, .74) });
        face.Children.Add(
            new Ellipse { Margin = new Thickness(2.35),
                          Fill = Glaze(1.15, "#68FFFFFF", "#2AF4FDFF", "#13D2F2FF", "#1AABDDFF", "#46FFFFFF"),
                          Stroke =
                              Glaze(1.1, "#F8FFFFFF", "#B8FFFFFF", "#44E7FAFF", "#70FFFFFF", "#EAFFFFFF"),
                          StrokeThickness = 1.1 });
        face.Children.Add(new Ellipse { Margin = new Thickness(3.1), Fill = Frost() });
        var inner =
            new RadialGradientBrush { Center = new Point(.51, .47), GradientOrigin = new Point(.51, .47),
                                      RadiusX = .5, RadiusY = .5 };
        inner.GradientStops.Add(new GradientStop(Tint("#005CA7CC"), .70));
        inner.GradientStops.Add(new GradientStop(Tint("#1C579BC1"), .96));
        inner.GradientStops.Add(new GradientStop(Tint("#38FFFFFF"), 1));
        face.Children.Add(new Ellipse { Margin = new Thickness(3.2), Fill = inner });
        bool solid = style.Finish == 1, white = style.Hue == 6;
        if (style.Finish == 0 && style.Hue != 0)
        {
            face.Children.Add(new Ellipse { Margin = new Thickness(3.1), Fill = Swatch(style.Hue),
                                            Opacity = white ? .13 : .17 });
        }
        else if (style.Finish != 0)
        {
            face.Children.Clear();
            face.Children.Add(new Ellipse { Margin = new Thickness(1.9),
                                            Fill = solid ? Swatch(style.Hue) : B("#05000000"),
                                            Stroke = solid ? B(white ? "#88303842" : "#98FFFFFF") : null,
                                            StrokeThickness = 1 });
        }
        var glyph = Geometry.Parse(Symbols[style.Symbol]);
        glyph.Freeze();
        double weight = style.Symbol == 2 ? 1.65 : 2.05;
        if (!solid)
            face.Children.Add(new System.Windows.Shapes.Path {
                Data = glyph, Stroke = B(white ? "#CD15202C" : "#D4F9FDFF"), StrokeThickness = weight + 1.7,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, Width = 24, Height = 24
            });
        var ink = solid ? (white ? Swatch(0) : Brushes.White) : Swatch(style.Hue);
        face.Children.Add(
            new System.Windows.Shapes.Path { Data = glyph, Stroke = ink, StrokeThickness = weight,
                                             StrokeLineJoin = PenLineJoin.Round,
                                             StrokeStartLineCap = PenLineCap.Round,
                                             StrokeEndLineCap = PenLineCap.Round, Width = 24, Height = 24 });
        if (style.Size != 42)
            face.LayoutTransform = new ScaleTransform(style.Size / 42.0, style.Size / 42.0);
        face.RenderTransformOrigin = new Point(.5, .5);
        face.RenderTransform = new ScaleTransform(1, 1);
        return face;
    }
    void Glow(bool hover)
    {
        var time = TimeSpan.FromMilliseconds(hover ? 125 : 175);
        var fade =
            new System.Windows.Media.Animation.DoubleAnimation(hover ? 1 : look.OpacityPercent / 100.0, time);
        var size = new System.Windows.Media.Animation.DoubleAnimation(
            hover ? 1.065 : 1, time) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase {
            EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
        } };
        var focus = orb.Tag as ScaleTransform;
        if (focus != null && SystemParameters.ClientAreaAnimation)
        {
            var settle = new System.Windows.Media.Animation.DoubleAnimation(
                hover ? .88 : 1, time) { EasingFunction = new System.Windows.Media.Animation.CubicEase {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            } };
            focus.BeginAnimation(ScaleTransform.ScaleXProperty, settle);
            focus.BeginAnimation(ScaleTransform.ScaleYProperty, settle);
        }
        orb.BeginAnimation(OpacityProperty, fade);
        orb.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, size);
        orb.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, size);
    }
    Mist()
    {
        Base(this);
        ShowActivated = false;
        Width = Height = look.Size;
        Cursor = Cursors.Hand;
        Content = orb = Lens(look);
        AttachBehavior();
        AttachEdge();
        SourceInitialized += delegate
        {
            Silent(this);
            scale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            R work = F.Screen.PrimaryScreen.WorkingArea;
            int x = work.Right - (int)(65 * scale), y = work.Top + work.Height / 3;
            try
            {
                var p = File.ReadAllLines(cfg);
                int a = int.Parse(p[0]), b = int.Parse(p[1]);
                x = a;
                y = b;
                quick = p[2] == "1";
            }
            catch
            {
            }
            anchor = new G.Point(x, y);
            Place(x, y, true, true);
            AttachShortcut();
            AttachTray();
            HwndSource.FromHwnd(H(this)).AddHook(Hook);
        };
        MouseEnter += delegate
        {
            WakeOrb();
            Glow(true);
        };
        MouseLeave += delegate
        {
            Glow(false);
            WakeOrb();
        };
        MouseLeftButtonDown += delegate
        {
            if (countdown != null)
            {
                ClearCountdown();
                return;
            }
            origin = F.Cursor.Position;
            start = new R((int)Math.Round(Left * scale), (int)Math.Round(Top * scale), 0, 0);
            drag = false;
            CaptureMouse();
        };
        MouseMove += delegate
        {
            if (!IsMouseCaptured)
                return;
            var p = F.Cursor.Position;
            int dx = p.X - origin.X, dy = p.Y - origin.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 4)
                drag = true;
            if (drag)
                Place(start.X + dx, start.Y + dy, false);
        };
        MouseLeftButtonUp += delegate
        {
            if (!IsMouseCaptured)
                return;
            ReleaseMouseCapture();
            if (drag)
            {
                DropOrb();
                WakeOrb();
            }
            else
                Begin();
        };
        MouseRightButtonUp += delegate
        {
            if (countdown != null)
            {
                ClearCountdown();
                return;
            }
            Menu();
        };
    }
    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 786 && shortcut.Accepts(w.ToInt32(), l.ToInt64()))
        {
            handled = true;
            if (!CaptureOwnShortcut())
                Dispatcher.BeginInvoke(new Action(() =>
                                                  {
                                                      if (shortcut.Accepts(w.ToInt32(), l.ToInt64()) &&
                                                          !CaptureOwnShortcut())
                                                          KeyboardCapture();
                                                  }));
        }
        if (msg == 126)
            Dispatcher.BeginInvoke(new Action(() =>
                                              {
                                                  WakeOrb();
                                                  Place((int)(Left * scale), (int)(Top * scale), true);
                                              }));
        return IntPtr.Zero;
    }
    G.Point anchor;
    void Place(int x, int y, bool clamp, bool fromAnchor = false)
    {
        int d = (int)Math.Ceiling(scale * look.Size);
        int shift = fromAnchor ? 1 : d / 2;
        R r = F.Screen.FromPoint(new G.Point(x + shift, y + shift)).WorkingArea;
        if (clamp)
        {
            x = Math.Max(r.Left, Math.Min(r.Right - d, x));
            y = Math.Max(r.Top, Math.Min(r.Bottom - d, y));
        }
        Left = x / scale;
        Top = y / scale;
    }
    void Remember()
    {
        anchor = new G.Point((int)Math.Round(Left * scale), (int)Math.Round(Top * scale));
        if (File.Exists(cfg))
            File.Copy(cfg, cfg + ".bak", true);
        File.WriteAllLines(cfg, new[] { Math.Round(Left * scale).ToString(),
                                        Math.Round(Top * scale).ToString(), quick ? "1" : "0" });
    }
    void Recover()
    {
        if (!active)
            return;
        if (countdown != null)
        {
            ClearCountdown();
            return;
        }
        if (shot != null)
        {
            shot.Close();
            return;
        }
        active = false;
        if (previous != IntPtr.Zero)
            SetForegroundWindow(previous);
        WatchFullScreen();
        if (!hiddenForFullScreen)
        {
            Show();
            WakeOrb();
        }
    }
    static BitmapSource Grab(R r)
    {
        using (var bmp = new G.Bitmap(r.Width, r.Height, G.Imaging.PixelFormat.Format32bppRgb))
        {
            using (var g = G.Graphics.FromImage(bmp))
                g.CopyFromScreen(r.Location, G.Point.Empty, r.Size, G.CopyPixelOperation.SourceCopy);
            var bits = bmp.LockBits(new R(0, 0, r.Width, r.Height), G.Imaging.ImageLockMode.ReadOnly,
                                    bmp.PixelFormat);
            try
            {
                var src = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgr32, null, bits.Scan0,
                                              bits.Stride * r.Height, bits.Stride);
                src.Freeze();
                return src;
            }
            finally
            {
                bmp.UnlockBits(bits);
            }
        }
    }
    partial class Shot : Window
    {
        Canvas root = new Canvas(), paper = new Canvas(), ink = new Canvas(),
               ui = new Canvas { IsHitTestVisible = false };
        BitmapSource src;
        double k;
        Rect box, old;
        Point a;
        int mode, op;
        bool quick;
        Shape shape;
        TextBox edit;
        static void Put(Canvas c, UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            if (!c.Children.Contains(e))
                c.Children.Add(e);
        }
        Point Pos(MouseEventArgs e)
        {
            var p = e.GetPosition(root);
            return new Point(Math.Max(0, Math.Min(Width, p.X)), Math.Max(0, Math.Min(Height, p.Y)));
        }
        int Edge(Point p)
        {
            var r = box;
            r.Inflate(6, 6);
            if (box.Width == 0 || !r.Contains(p))
                return 0;
            return (Math.Abs(p.X - box.Left) < 6    ? 1
                    : Math.Abs(p.X - box.Right) < 6 ? 2
                                                    : 0) |
                   (Math.Abs(p.Y - box.Top) < 6      ? 4
                    : Math.Abs(p.Y - box.Bottom) < 6 ? 8
                                                     : 0);
        }
        void Down(object s, MouseButtonEventArgs e)
        {
            if (busy || op != 0 || InTools() || moving || (edit != null && edit.IsMouseOver))
                return;
            Commit();
            Focus();
            a = Pos(e);
            old = box;
            if (e.ClickCount >= 2 && box.Contains(a) && mode == 0 && box.Width > 0)
            {
                Copy();
                return;
            }
            int edge = Edge(a);
            if (mode == 0 && edge > 0)
                op = edge;
            else if (box.Width == 0 || !box.Contains(a))
            {
                if (box.Width > 0)
                    Reset();
                passedThreshold = false;
                op = 16;
            }
            else if (mode == 0)
                op = 17;
            else if (mode == 7)
            {
                Number();
                return;
            }
            else if (mode == 4)
            {
                edit = new TextBox { Foreground = color,
                                     FontSize = FontPixels,
                                     FontWeight = FontWeights.Bold,
                                     Background = B("#45202020"),
                                     CaretBrush = Brushes.White,
                                     MinWidth = 55,
                                     BorderThickness = new Thickness(1) };
                Put(ink, edit, a.X, a.Y);
                State();
                edit.Focus();
                return;
            }
            else
            {
                op = 18;
                shape = mode == 6   ? (Shape) new Ellipse()
                        : mode == 1 ? (Shape) new Rectangle()
                        : mode == 2 ? new System.Windows.Shapes.Path() as Shape
                        : mode == 3 ? new Polyline() as Shape
                                    : new Rectangle();
                if (mode != 5)
                {
                    shape.Stroke = color;
                    shape.StrokeThickness = Weight;
                    shape.StrokeLineJoin = PenLineJoin.Round;
                    shape.StrokeStartLineCap = shape.StrokeEndLineCap = PenLineCap.Round;
                }
                if (mode == 3)
                    ((Polyline)shape).Points.Add(a);
                if (mode == 5)
                    shape.Fill = B("#80888888");
                ink.Children.Add(shape);
            }
            CaptureMouse();
            Draw();
        }
        void MoveMouse(object s, MouseEventArgs e)
        {
            if (moving || busy)
                return;
            Point p = Pos(e);
            if (op == 0)
            {
                HoverWindow(p);
                int z = Edge(p);
                root.Cursor = InTools()           ? Cursors.Arrow
                              : mode != 0         ? Cursors.Cross
                              : z == 1 || z == 2  ? Cursors.SizeWE
                              : z == 4 || z == 8  ? Cursors.SizeNS
                              : z == 5 || z == 10 ? Cursors.SizeNWSE
                              : z != 0            ? Cursors.SizeNESW
                              : box.Contains(p)   ? Cursors.SizeAll
                                                  : Cursors.Cross;
                return;
            }
            if (op == 16)
                TraceSelection(p);
            else if (op == 17)
            {
                double x = Math.Max(0, Math.Min(Width - old.Width, old.X + p.X - a.X)),
                       y = Math.Max(0, Math.Min(Height - old.Height, old.Y + p.Y - a.Y));
                box = new Rect(x, y, old.Width, old.Height);
            }
            else if (op == 18)
            {
                if (mode == 3)
                    ((Polyline)shape).Points.Add(p);
                else if (mode == 2)
                {
                    Vector v = p - a;
                    if (v.Length < 1)
                        return;
                    v.Normalize();
                    Vector n = new Vector(-v.Y, v.X);
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(a, false, false);
                        c.LineTo(p, true, false);
                        c.LineTo(p - v * (10 + Weight) + n * (4 + Weight * .7), true, false);
                        c.BeginFigure(p, false, false);
                        c.LineTo(p - v * (10 + Weight) - n * (4 + Weight * .7), true, false);
                    }
                    ((System.Windows.Shapes.Path)shape).Data = g;
                }
                else
                {
                    Rect r = new Rect(a, p);
                    Put(ink, shape, r.X, r.Y);
                    shape.Width = r.Width;
                    shape.Height = r.Height;
                }
                return;
            }
            else
                box = new Rect(new Point((op & 1) > 0 ? p.X : old.Left, (op & 4) > 0 ? p.Y : old.Top),
                               new Point((op & 2) > 0 ? p.X : old.Right, (op & 8) > 0 ? p.Y : old.Bottom));
            Draw();
        }
        void Up(object s, MouseButtonEventArgs e)
        {
            if (op == 0)
                return;
            MoveMouse(s, e);
            int last = op;
            op = 0;
            ReleaseMouseCapture();
            if (last == 16)
                ResolveClick();
            pending = new Rect();
            if (box.Width * k < 2 || box.Height * k < 2)
            {
                Reset();
                return;
            }
            if (last == 18 && mode == 5)
            {
                Rect r = new Rect(a, Pos(e));
                if (r.Width < 1 || r.Height < 1)
                    ink.Children.Remove(shape);
                else
                {
                    var crop = new CroppedBitmap(src, Pixels(r));
                    var small = new TransformedBitmap(
                        crop, new ScaleTransform(
                                  Math.Max(1, Math.Round(crop.PixelWidth / BlockSize)) / crop.PixelWidth,
                                  Math.Max(1, Math.Round(crop.PixelHeight / BlockSize)) / crop.PixelHeight));
                    shape.Fill = new ImageBrush(small);
                    RenderOptions.SetBitmapScalingMode(shape, BitmapScalingMode.NearestNeighbor);
                }
            }
            if (last == 18)
            {
                if (mode == 3 && (Pos(e) - a).Length < 1 && ((Polyline)shape).Points.Count <= 2)
                    ((Polyline)shape).Points.Add(new Point(a.X + .1, a.Y));
                if ((Pos(e) - a).Length < 1 && mode != 3)
                    ink.Children.Remove(shape);
                if (ink.Children.Contains(shape))
                    history.Clear();
            }
            Draw();
            if (last == 16 && quick && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                Copy();
        }
        void Commit()
        {
            if (edit == null)
                return;
            var t = edit;
            edit = null;
            ink.Children.Remove(t);
            if (t.Text.Length > 0)
            {
                history.Clear();
                Put(ink,
                    new TextBlock { Text = t.Text, FontSize = t.FontSize, FontWeight = FontWeights.Bold,
                                    Foreground = t.Foreground },
                    Canvas.GetLeft(t) + 2, Canvas.GetTop(t) + 1);
            }
            State();
            Focus();
        }
        Int32Rect Pixels(Rect r)
        {
            int x = Math.Min(src.PixelWidth - 1, (int)Math.Round(r.Left * k)),
                y = Math.Min(src.PixelHeight - 1, (int)Math.Round(r.Top * k));
            return new Int32Rect(x, y,
                                 Math.Max(1, Math.Min(src.PixelWidth, (int)Math.Round(r.Right * k)) - x),
                                 Math.Max(1, Math.Min(src.PixelHeight, (int)Math.Round(r.Bottom * k)) - y));
        }
        BitmapSource Result()
        {
            Commit();
            var p = Pixels(box);
            var crop = new CroppedBitmap(src, p);
            if (ink.Children.Count == 0)
                return crop;
            // Mask previews use display coordinates and can be rounded by the
            // desktop's DPI. Composite only the original integer pixel areas.
            var previews = new System.Collections.Generic.List<MaskLayer>();
            foreach (UIElement child in ink.Children)
            {
                var mask = child as MaskLayer;
                if (mask != null)
                    previews.Add(mask);
            }
            if (previews.Count == ink.Children.Count)
                return Composite(crop, p, false);

            try
            {
                foreach (var mask in previews)
                    mask.Opacity = 0;
                return Composite(crop, p, true);
            }
            finally
            {
                foreach (var mask in previews)
                    mask.Opacity = 1;
            }
        }
        BitmapSource Composite(BitmapSource crop, Int32Rect p, bool drawAnnotations)
        {
            paper.Measure(new Size(Width, Height));
            paper.Arrange(new Rect(0, 0, Width, Height));
            paper.UpdateLayout();
            var v = new DrawingVisual();
            using (var g = v.RenderOpen())
            {
                g.DrawImage(crop, new Rect(0, 0, p.Width, p.Height));
                if (drawAnnotations)
                {
                    var brush = new VisualBrush(ink) {
                        ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = new Rect(p.X / k, p.Y / k, p.Width / k, p.Height / k),
                        Stretch = Stretch.Fill, AutoLayoutContent = false
                    };
                    g.DrawRectangle(brush, null, new Rect(0, 0, p.Width, p.Height));
                }
                ExportMasks(g, p);
            }
            var bmp = new RenderTargetBitmap(p.Width, p.Height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            return bmp;
        }
        static void Encode(BitmapSource b, Stream f)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            png.Save(f);
        }
        void Save()
        {
            if (busy)
                return;
            var d = new SaveFileDialog { Filter = "PNG 图片|*.png",
                                         FileName = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") };
            if (d.ShowDialog(this) != true)
                return;
            try
            {
                var image = Result();
                WritePng(d.FileName, image);
                Recent.Add(image);
                Close();
            }
            catch (Exception ex)
            {
                Error(ex);
                Failure("保存失败，请更换路径");
            }
        }
        static void WritePng(string dest, BitmapSource img)
        {
            string tmp = IO.Combine(IO.GetDirectoryName(dest), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write)) Encode(img, f);
                if (File.Exists(dest))
                {
                    File.Copy(dest, dest + "." + DateTime.Now.Ticks + ".bak");
                    File.Replace(tmp, dest, null);
                }
                else
                    File.Move(tmp, dest);
            }
            finally
            {
                if (File.Exists(tmp))
                    File.Delete(tmp);
            }
        }
    }
}
