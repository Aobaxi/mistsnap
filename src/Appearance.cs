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
    // Appearance is independent of position.ini and of Windows' own theme.
    struct Look
    {
        public int Theme, Hue, Symbol, Finish, Size, OpacityPercent;
        public static Look Default
        {
            get {
                return new Look { Size = 42, OpacityPercent = 91 };
            }
        }
        public string Encode()
        {
            return String.Join(",", new int[] { 1, Theme, Hue, Symbol, Finish, Size, OpacityPercent });
        }
        public static bool Parse(string text, out Look value)
        {
            value = Default;
            var parts = text.Trim().Split(',');
            var numbers = new int[7];
            if (parts.Length != 7)
                return false;
            for (int i = 0; i < 7; i++)
                if (!Int32.TryParse(parts[i], out numbers[i]))
                    return false;
            if (numbers[0] != 1 || numbers[1] < 0 || numbers[1] > 2 || numbers[2] < 0 ||
                numbers[2] >= Hues.Length || numbers[3] < 0 || numbers[3] >= Symbols.Length ||
                numbers[4] < 0 || numbers[4] > 2 || numbers[5] < 28 || numbers[5] > 64 || numbers[6] < 30 ||
                numbers[6] > 100)
                return false;
            value = new Look { Theme = numbers[1],  Hue = numbers[2],  Symbol = numbers[3],
                               Finish = numbers[4], Size = numbers[5], OpacityPercent = numbers[6] };
            return true;
        }
        public static Look Load(string file)
        {
            Look result;
            foreach (var path in new[] { file, file + ".bak" })
            {
                try
                {
                    if (File.Exists(path) && Parse(File.ReadAllText(path), out result))
                        return result;
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
            return Default;
        }
        public void Write(string path)
        {
            string data = Encode();
            Look check;
            if (!Parse(data, out check))
                throw new ArgumentException();
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, data);
                if (File.ReadAllText(temp) != data)
                    throw new IOException();
                if (File.Exists(path))
                {
                    string before = File.ReadAllText(path);
                    if (before == data)
                        return;
                    string backup = Parse(before, out check) ? path + ".bak"
                                                             : path + ".invalid-" + DateTime.UtcNow.Ticks;
                    File.Copy(path, backup, true);
                    if (File.ReadAllText(backup) != before)
                        throw new IOException();
                    File.Replace(temp, path, null);
                }
                else
                    File.Move(temp, path);
                if (File.ReadAllText(path) != data)
                    throw new IOException();
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }
    static Look look = Look.Default;
    static string preferences
    {
        get {
            return IO.Combine(home, "appearance.ini");
        }
    }
    static readonly string[] Hues = { "#182D40", "#2F70CF", "#068878", "#7956C7",
                                      "#BB4267", "#C56A1C", "#FFFFFF" };
    static readonly string[] HueNames = { "墨蓝", "海蓝", "青绿", "紫罗兰", "玫瑰", "琥珀", "月白" };
    static readonly string[] SymbolNames = { "取景框", "相机", "光圈", "剪刀", "对焦", "星芒" };
    static readonly string[] Symbols = {
        "M 9,4 H 6.4 Q 3,4 3,7.4 V 9.5 M 15,4 H 17.6 Q 21,4 21,7.4 V 9.5 M 3,14.5 V 16.6 Q 3,20 6.4,20 H 9 " +
        "M 15,20 H 17.6 Q 21,20 21,16.6 V 14.5 M 15,12 A 3,3 0 1 1 9,12 A 3,3 0 1 1 15,12",
        "M4.5 6.8 H7.6 L9.3 4 H14.7 L16.4 6.8 H19.5 Q22 6.8 22 9.3 V17.5 Q22 20 19.5 20 H4.5 Q2 20 2 17.5 " +
        "V9.3 Q2 6.8 4.5 6.8 Z M16 13 A4 4 0 1 1 8 13 A4 4 0 1 1 16 13",
        "M21.5 12 A9.5 9.5 0 1 1 2.5 12 A9.5 9.5 0 1 1 21.5 12 M16 12 L10.58 21.39 M14 15.46 L3.15 15.46 " +
        "M10 15.46 L4.58 6.07 M8 12 L13.42 2.61 M10 8.54 L20.85 8.54 M14 8.54 L19.42 17.93",
        "M9 6.5 A3 3 0 1 1 3 6.5 A3 3 0 1 1 9 6.5 M9 17.5 A3 3 0 1 1 3 17.5 A3 3 0 1 1 9 17.5 M8.1 8.6 " +
        "L20.5 19 M8.1 15.4 L20.5 5",
        "M20 12 A8 8 0 1 1 4 12 A8 8 0 1 1 20 12 M12 2 V7 M12 17 V22 M2 12 H7 M17 12 H22 M13.3 12 A1.3 1.3 " +
        "0 1 1 10.7 12 A1.3 1.3 0 1 1 13.3 12",
        "M10 4 Q10.8 12 18 13 Q10.8 14 10 22 Q9.2 14 2 13 Q9.2 12 10 4 Z M18.5 2 V8 M15.5 5 H21.5"
    };
    static Brush Swatch(int index)
    {
        return B(Hues[index]);
    }
    static FrameworkElement Symbol(int n, Brush shade, double size)
    {
        var path = new System.Windows.Shapes.Path { Width = 24,
                                                    Height = 24,
                                                    Data = Geometry.Parse(Symbols[n]),
                                                    Stroke = shade,
                                                    StrokeThickness = n == 2 ? 1.65 : 1.9,
                                                    StrokeLineJoin = PenLineJoin.Round,
                                                    StrokeStartLineCap = PenLineCap.Round,
                                                    StrokeEndLineCap = PenLineCap.Round };
        return new Viewbox { Width = size,
                             Height = size,
                             Child = path,
                             UseLayoutRounding = false,
                             VerticalAlignment = VerticalAlignment.Center,
                             HorizontalAlignment = HorizontalAlignment.Center };
    }
    void ApplyAppearance(Look next, bool persist)
    {
        if (persist)
            next.Write(preferences);
        var oldSize = Width;
        bool rebuild = look.Hue != next.Hue || look.Symbol != next.Symbol || look.Finish != next.Finish;
        look = next;
        Width = Height = next.Size;
        if (rebuild)
            Content = orb = Lens(next);
        else
        {
            if (oldSize != Width)
                orb.LayoutTransform = new ScaleTransform(next.Size / 42.0, next.Size / 42.0);
            orb.BeginAnimation(OpacityProperty, null);
            orb.Opacity = next.OpacityPercent / 100.0;
        }
        if (IsMouseOver)
            Glow(true);
        if (IsLoaded && oldSize != Width)
            Place(anchor.X, anchor.Y, true, true);
    }

    sealed class Rail : FrameworkElement
    {
        public int Value { get; private set; }
        readonly int low, high, step;
        readonly Skin skin;
        readonly Action<int, bool> changed;
        public Rail(Skin theme, string name, int min, int max, int increment, int initial,
                    Action<int, bool> onChange)
        {
            skin = theme;
            low = min;
            high = max;
            step = increment;
            Value = initial;
            changed = onChange;
            Width = 174;
            Height = 21;
            Focusable = true;
            Cursor = Cursors.Hand;
            AutomationProperties.SetName(this, name);
            AutomationProperties.SetItemStatus(this, Value.ToString());
            IsKeyboardFocusedChanged += delegate
            {
                InvalidateVisual();
            };
            MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                Focus();
                if (CaptureMouse())
                    Move(e.GetPosition(this).X);
            };
            MouseMove += (s, e) =>
            {
                if (IsMouseCaptured)
                    Move(e.GetPosition(this).X);
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!IsMouseCaptured)
                    return;
                e.Handled = true;
                Move(e.GetPosition(this).X);
                ReleaseMouseCapture();
            };
            LostMouseCapture += delegate
            {
                changed(Value, true);
            };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Right || e.Key == Key.Up)
                    Set(Value + step, true);
                else if (e.Key == Key.Left || e.Key == Key.Down)
                    Set(Value - step, true);
                else if (e.Key == Key.Home)
                    Set(low, true);
                else if (e.Key == Key.End)
                    Set(high, true);
                else
                    return;
                e.Handled = true;
            };
        }
        public void Set(int v, bool commit)
        {
            Sync(v);
            changed(Value, commit);
        }
        public void Sync(int v)
        {
            Value = (int)Clamp(v, low, high);
            AutomationProperties.SetItemStatus(this, Value.ToString());
            InvalidateVisual();
        }
        void Move(double x)
        {
            int v =
                low + step * (int)Math.Round((high - low) * Clamp((x - 7) / (ActualWidth - 14), 0, 1) / step);
            if (v != Value)
                Set(v, false);
        }
        protected override void OnRender(DrawingContext g)
        {
            double w = ActualWidth - 14, y = ActualHeight * .5;
            if (w <= 0)
                return;
            var center = new Point(7 + w * (Value - low) / (high - low), y);
            g.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            g.DrawRoundedRectangle(skin.track, null, new Rect(7, y - 1.5, w, 3), 1.5, 1.5);
            g.DrawRoundedRectangle(skin.text, null, new Rect(7, y - 1.5, center.X - 7, 3), 1.5, 1.5);
            if (IsKeyboardFocused)
                g.DrawEllipse(skin.line, null, center, 8, 8);
            g.DrawEllipse(skin.panel, new Pen(skin.text, 1.6), center, 5.1, 5.1);
        }
    }
    static StackPanel Band(Skin t, string name, string value)
    {
        var r = Row(Label(name, t.muted, 11));
        r.Margin = new Thickness(10, 4, 10, 3);
        if (value != null)
        {
            r.Children.Add(Gap(7));
            r.Children.Add(Label(value, t.text, 11));
        }
        return r;
    }
    static Grid Mark(UIElement child, Skin t, bool chosen, bool circle = false)
    {
        var g = new Grid();
        g.Children.Add(child);
        if (chosen)
        {
            if (circle)
                g.Children.Add(
                    new Ellipse { Stroke = t.text, StrokeThickness = 1.3, Width = 22, Height = 22 });
            else
                g.Children.Add(new Ellipse { Width = 3, Height = 3, Fill = t.text,
                                             HorizontalAlignment = HorizontalAlignment.Center,
                                             VerticalAlignment = VerticalAlignment.Bottom,
                                             Margin = new Thickness(0, 0, 0, 1.6) });
        }
        return g;
    }
    static StackPanel Options()
    {
        var r = Row();
        r.HorizontalAlignment = HorizontalAlignment.Center;
        return r;
    }
    static Border Styles(Skin t, Look initial, Action back, Action<Look, bool> change, Action reload)
    {
        var col = new StackPanel { Width = MenuWidth };
        var state = initial;
        Action syncFields = null;
        var title = Label("外观", t.text, 12);
        Action<Look, bool, bool> set = (next, commit, refresh) =>
        {
            try
            {
                change(next, commit);
                if (commit)
                {
                    state = next;
                    title.Text = "外观";
                }
                if (refresh)
                    reload();
            }
            catch (Exception err)
            {
                Error(err);
                change(state, false);
                if (syncFields != null)
                    syncFields();
                title.Text = "保存失败";
            }
        };
        var header = Row(t.Btn(Icon("left", t.text, 16), back, "返回", null, 28, 28), Gap(2), title);
        var reset = t.Btn(Label("恢复默认", t.muted, 11), () => set(Look.Default, true, true), "恢复默认外观",
                          null, 60, 26, null, 7);
        var top = Line(header, reset);
        top.Margin = new Thickness(0, 0, 2, 0);
        col.Children.Add(top);
        col.Children.Add(Divider(t));
        Action<string, string[], int, Action<int>> group = (caption, list, current, select) =>
        {
            var line = Options();
            for (int i = 0; i < list.Length; i++)
            {
                int n = i;
                var text = Label(list[n], n == current ? t.text : t.muted, 12);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                line.Children.Add(t.Btn(Mark(text, t, n == current), () => select(n), caption + " " + list[n],
                                        null, 60, 29, null, 7));
            }
            col.Children.Add(Band(t, caption, null));
            col.Children.Add(line);
        };
        group("界面主题", new[] { "随系统", "浅色", "深色" }, state.Theme,
              i =>
              {
                  var n = state;
                  if (n.Theme != i)
                  {
                      n.Theme = i;
                      set(n, true, true);
                  }
              });
        col.Children.Add(Divider(t));
        col.Children.Add(Band(t, "悬浮按钮", HueNames[state.Hue] + " · " + SymbolNames[state.Symbol]));
        var colors = Options();
        for (int i = 0; i < Hues.Length; i++)
        {
            int j = i;
            var swatch = new Ellipse { Fill = Swatch(j), Width = 15, Height = 15, Stroke = B("#4432353A"),
                                       StrokeThickness = 1 };
            colors.Children.Add(t.Btn(Mark(swatch, t, state.Hue == j, true),
                                      () =>
                                      {
                                          var n = state;
                                          n.Hue = j;
                                          set(n, true, true);
                                      },
                                      HueNames[j], "", 26, 28, null, 7));
        }
        col.Children.Add(colors);
        var icons = Options();
        for (int i = 0; i < Symbols.Length; i++)
        {
            int j = i;
            icons.Children.Add(t.Btn(Mark(Symbol(j, t.text, 17), t, state.Symbol == j),
                                     () =>
                                     {
                                         var n = state;
                                         n.Symbol = j;
                                         set(n, true, true);
                                     },
                                     SymbolNames[j], "", 30, 31, null, 7));
        }
        col.Children.Add(icons);
        group("底样", new[] { "玻璃", "实色", "无底" }, state.Finish,
              i =>
              {
                  var n = state;
                  n.Finish = i;
                  set(n, true, true);
              });
        col.Children.Add(Divider(t));
        var size = Label(state.Size.ToString(), t.text, 12);
        var opacity = Label(state.OpacityPercent + "%", t.text, 12);
        var sizeRow = Line(Label("尺寸", t.muted, 11), size);
        sizeRow.Height = 19;
        col.Children.Add(sizeRow);
        col.Children.Add(new Rail(t, "按钮尺寸", 28, 64, 2, state.Size,
                                  (v, commit) =>
                                  {
                                      var n = state;
                                      n.Size = v;
                                      size.Text = v.ToString();
                                      set(n, commit, false);
                                  }));
        var opacityRow = Line(Label("不透明度", t.muted, 11), opacity);
        opacityRow.Height = 19;
        col.Children.Add(opacityRow);
        col.Children.Add(new Rail(t, "不透明度", 30, 100, 1, state.OpacityPercent,
                                  (v, commit) =>
                                  {
                                      var n = state;
                                      n.OpacityPercent = v;
                                      opacity.Text = v + "%";
                                      set(n, commit, false);
                                  }));
        var sizeRail = (Rail)col.Children[col.Children.Count - 3];
        var opacityRail = (Rail)col.Children[col.Children.Count - 1];
        syncFields = delegate
        {
            sizeRail.Sync(state.Size);
            opacityRail.Sync(state.OpacityPercent);
            size.Text = state.Size.ToString();
            opacity.Text = state.OpacityPercent + "%";
        };
        return t.Panel(col, 12, 5);
    }
}
