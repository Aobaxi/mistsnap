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
    static readonly Dictionary<string, string> Icons = new Dictionary<string, string> {
        { "recent", "M3.5 10 A8.8 8.8 0 1 1 4 16 M2 4 V10 H8 M12 7 V12 L15 14" },
        { "mask", "M12 2 L20 5 V11 Q20 18 12 22 Q4 18 4 11 V5 Z M8.5 12 L11 14.5 L16 9" },
        { "ocr", "M3 8 V5 Q3 3 5 3 H8 M16 3 H19 Q21 3 21 5 V8 M21 16 V19 Q21 21 19 21 H16 M8 21 H5 Q3 21 3 " +
                 "19 V16 M8 8 H16 M12 8 V16 M10 16 H14" },
        { "snap", "M3 3 V21 M6 12 H14 M10 8 L6 12 L10 16 M17 5 H21 V19 H17 Z" },
        { "moon", "M10 3 A9.4 9.4 0 1 0 21 14 A8.8 8.8 0 0 1 10 3 Z" },
        { "behavior", "M3 5 H14 M3 12 H9 M3 19 H10 M13 9 L21 13 L17.5 14.5 L16 18 Z M17.5 14.5 L21 19" },
        { "tune", "M3 6 H7 M13 6 H21 M3 18 H12 M18 18 H21 M13 6 A3 3 0 1 1 7 6 A3 3 0 1 1 13 6 M18 18 A3 3 " +
                  "0 1 1 12 18 A3 3 0 1 1 18 18" },
        { "crop", "M3 8 V5 Q3 3 5 3 H8 M16 3 H19 Q21 3 21 5 V8 M21 16 V19 Q21 21 19 21 H16 M8 21 H5 Q3 21 " +
                  "3 19 V16 M8 12 H16 M12 8 V16" },
        { "screen", "M5 4 H19 Q21.5 4 21.5 6.5 V15 Q21.5 17 19 17 H5 Q2.5 17 2.5 15 V6.5 Q2.5 4 5 4 Z M12 " +
                    "17 V21 M8 21 H16" },
        { "clock", "M20.5 13.5 A8.5 8.5 0 1 1 3.5 13.5 A8.5 8.5 0 1 1 20.5 13.5 M12 13.5 L16 9.5 M9 2 H15 " +
                   "M18.5 7 L20 5.5" },
        { "power", "M12 2 V11 M6.2 5.5 A9 9 0 1 0 17.8 5.5" },
        { "start", "M5.4 5.5 A9 9 0 1 1 3.2 14 M2.6 3.5 V9 H8 M10 8.6 L15.6 12 L10 15.4 Z" },
        { "move", "M3.3 2.5 L20.5 10.1 L13 12.9 L10.1 20.5 Z M13 13 L20 20" },
        { "rect", "M5 4 H19 Q21 4 21 6 V18 Q21 20 19 20 H5 Q3 20 3 18 V6 Q3 4 5 4 Z" },
        { "oval", "M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 Z" },
        { "arrow", "M4 20 L19.6 4.4 M7.8 4.4 H19.6 V16.2" },
        { "pen", "M4 15 L15.8 3.2 Q17.2 1.8 18.6 3.2 L21 5.6 Q22.1 6.9 20.7 8.4 L9 20 L2.8 21.2 Z M13.7 " +
                 "5.4 L18.6 10.3 M4 15 L9 20" },
        { "type", "M4 7 V4 H20 V7 M12 4 V20 M8 20 H16" },
        { "pixel", "M3 3 H10 V10 H3 Z M14 14 H21 V21 H14 Z M14 3 H16 V5 H14 Z M20 3 H21 V4 H20 Z M18 8 H20 " +
                   "V10 H18 Z M4 14 H6 V16 H4 Z M9 15 H10 V16 H9 Z M7 20 H9 V21 H7 Z" },
        { "number", "M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 Z M10 9.8 L12.6 8 V16" },
        { "undo", "M9 5 L3 11 L9 17 M4 11 H14 Q21 11 21 18" },
        { "redo", "M15 5 L21 11 L15 17 M20 11 H10 Q3 11 3 18" },
        { "save", "M12 2.5 V15.5 M6.7 10.4 L12 15.7 L17.3 10.4 M3 15 V19 Q3 21 5 21 H19 Q21 21 21 19 V15" },
        { "pin", "M10.5 4 L20 13.5 M9 5.5 L12 2.5 M18.5 15 L21.5 12 M11.2 5.3 L7.9 10.3 L4 11.5 L12.5 20 " +
                 "L13.7 16.1 L18.7 12.8 M8.2 15.8 L2.7 21.3" },
        { "copy", "M10 8 H19 Q21 8 21 10 V19 Q21 21 19 21 H10 Q8 21 8 19 V10 Q8 8 10 8 Z M4.5 15.7 Q3 15.5 " +
                  "3 13.8 V5 Q3 3 5 3 H14 Q16 3 16 5" },
        { "close", "M5.5 5.5 L18.5 18.5 M18.5 5.5 L5.5 18.5" },
        { "check", "M4 12.5 L9.5 18 L20 6.5" },
        { "tray", "M3 15 V18 Q3 20 5 20 H19 Q21 20 21 18 V15 M7 11 L12 6 L17 11" },
        { "edge", "M4 4 H20 V20 H4 Z M10 4 V20 M16 9 L13 12 L16 15" },
        { "scroll", "M5 7 V4 Q5 2 7 2 H17 Q19 2 19 4 V7 M5 16 V20 Q5 22 7 22 H17 Q19 22 19 20 V16 M12 7 " +
                    "V17 M8 13 L12 17 L16 13" },
        { "dragOut", "M13 4 H20 V11 M20 4 L10 14 M10 5 H6 Q4 5 4 7 V18 Q4 20 6 20 H17 Q19 20 19 18 V14" },
        { "keyboard",
          "M4 5 H20 Q22 5 22 7 V17 Q22 19 20 19 H4 Q2 19 2 17 V7 Q2 5 4 5 Z M6 9 H6.1 M10 9 H10.1 M14 9 " +
          "H14.1 M18 9 H18.1 M6 12 H6.1 M10 12 H10.1 M14 12 H14.1 M18 12 H18.1 M8.5 15 H15.5" },
        { "left", "M15 5 L8 12 L15 19" },
        { "right", "M9 5 L16 12 L9 19" }
    };
    new static FrameworkElement Icon(string name, Brush ink, double side = 19) {
        var g = new System.Windows.Shapes.Path { Width = 24, Height = 24, Data = Geometry.Parse(Icons[name]),
                                                 Stroke = ink, StrokeThickness = 1.95,
                                                 StrokeLineJoin = PenLineJoin.Round,
                                                 StrokeStartLineCap = PenLineCap.Round,
                                                 StrokeEndLineCap = PenLineCap.Round };
    return new Viewbox { Child = g,
                         Width = side,
                         Height = side,
                         VerticalAlignment = VerticalAlignment.Center,
                         HorizontalAlignment = HorizontalAlignment.Center,
                         UseLayoutRounding = false,
                         IsHitTestVisible = false };
}
static TextBlock Label(string text, Brush ink, double size = 13, bool bold = false)
{
    return new TextBlock { Text = text,
                           FontSize = size,
                           FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                           Foreground = ink,
                           VerticalAlignment = VerticalAlignment.Center,
                           FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI") };
}
static StackPanel Row(params UIElement[] items)
{
    var row =
        new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    foreach (var e in items)
        row.Children.Add(e);
    return row;
}
static Border Gap(double w = 8, double h = 1)
{
    return new Border { Width = w, Height = h };
}
static Border Tile(UIElement element, Brush fill, double radius = 8, double x = 0, double y = 0)
{
    return new Border { Child = element, Background = fill, CornerRadius = new CornerRadius(radius),
                        Padding = new Thickness(x, y, x, y), VerticalAlignment = VerticalAlignment.Center };
}
static double Clamp(double v, double lo, double hi)
{
    return Math.Max(lo, Math.Min(hi, v));
}
static void Fade(UIElement element, double initial, double end, int ms)
{
    if (!SystemParameters.ClientAreaAnimation)
        return;
    element.BeginAnimation(OpacityProperty, new DoubleAnimation(initial, end, TimeSpan.FromMilliseconds(ms)) {
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
    });
}
static void Hint(FrameworkElement item, string label, string key)
{
    AutomationProperties.SetName(item, label);
    if (key != null)
    {
        var row = Row(Label(label, Brushes.White, 12));
        if (key.Length > 0)
        {
            row.Children.Add(Gap(12));
            row.Children.Add(Label(key, B("#CED6E1"), 12));
        }
        var tip = new ToolTip { Content = Tile(row, B("#F521252D"), 8, 10, 6),
                                BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                                Padding = new Thickness(0), HasDropShadow = false };
        item.ToolTip = tip;
        ToolTipService.SetInitialShowDelay(item, 310);
        ToolTipService.SetBetweenShowDelay(item, 70);
    }
}
class Skin
{
    public readonly bool light;
    readonly bool isEditor;
    public readonly Brush panel, sub, text, muted, line, accent, selected, track, main;
    public readonly Color hover, pressed;
    public Skin(bool day, bool editor = false)
    {
        isEditor = editor;
        light = day;
        panel = B(day ? "#FCFFFFFF" : "#FC232426");
        sub = B(day ? "#F1F3F6" : "#18191B");
        text = B(day ? "#22262C" : "#F5F6F7");
        muted = B(day ? "#626A76" : "#B0B4BD");
        line = B(day ? "#1D364255" : "#27FFFFFF");
        accent = B(day ? "#116ADD" : "#69AAFF");
        selected = B(day ? "#E1EFFF" : "#284569");
        track = B(day ? "#D0D4DA" : "#55585D");
        main = Glaze(Math.PI / 2, day ? "#3189FD" : "#368FFF", day ? "#176CE7" : "#1770E9");
        if (editor)
        {
            accent = text;
            selected = B(day ? "#E8E8EA" : "#404145");
            hover = Tint(day ? "#24000000" : "#717377");
            pressed = Tint(day ? "#32000000" : "#808287");
            return;
        }
        hover = Tint(day ? "#10163253" : "#16FFFFFF");
        pressed = Tint(day ? "#1C163253" : "#24FFFFFF");
    }
    public Border Panel(UIElement body, double radius = 14, double pad = 6)
    {
        var shell = Tile(body, panel, radius, pad, pad);
        shell.BorderThickness = new Thickness(1);
        shell.BorderBrush = line;
        shell.Effect =
            new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, Direction = 270,
                                                                ShadowDepth = 4, Opacity = light ? .19 : .36,
                                                                Color = Tint("#080F1C") };
        shell.Cursor = Cursors.Arrow;
        return shell;
    }
    public Border Rule(bool vertical)
    {
        return vertical ? new Border { Width = 1, Height = 19, Background = line,
                                       Margin = new Thickness(6, 0, 6, 0) }
                        : new Border { Height = 1, Background = line, Margin = new Thickness(10, 6, 10, 6) };
    }
    public void Pointer(Button button, bool inside, bool down, bool animate)
    {
        var layer = (Grid)button.Content;
        var brush = (SolidColorBrush)((Border)layer.Children[1]).Background;
        var target = !inside || !button.IsEnabled ? Colors.Transparent : down ? pressed : hover;
        brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        if (animate && inside && !down && SystemParameters.ClientAreaAnimation)
        {
            brush.Color = target;
            brush.BeginAnimation(
                SolidColorBrush.ColorProperty,
                new ColorAnimation(Color.FromArgb(0, target.R, target.G, target.B), target,
                                   TimeSpan.FromMilliseconds(65)) { FillBehavior = FillBehavior.Stop });
        }
        else
            brush.Color = target;
    }
    public Button Btn(UIElement body, Action cmd, string name, string key = null, double w = 36,
                      double h = 36, Brush fill = null, double radius = 9)
    {
        if (body is StackPanel || body is TextBlock)
            ((FrameworkElement)body).HorizontalAlignment = HorizontalAlignment.Center;
        var bg = new SolidColorBrush(Colors.Transparent);
        var tile = Tile(body, fill ?? Brushes.Transparent, radius);
        var over = Tile(null, bg, radius);
        over.IsHitTestVisible = false;
        over.VerticalAlignment = VerticalAlignment.Stretch;
        var layer = new Grid { Background = Brushes.Transparent, Height = h };
        tile.Height = h;
        layer.Children.Add(tile);
        layer.Children.Add(over);
        var button = new Button { Height = h,
                                  Width = w,
                                  Content = layer,
                                  Cursor = Cursors.Hand,
                                  Background = Brushes.Transparent,
                                  BorderThickness = new Thickness(0),
                                  Template = new ControlTemplate(
                                      typeof(Button)) { VisualTree = new FrameworkElementFactory(
                                                            typeof(ContentPresenter)) },
                                  FocusVisualStyle = null };
        layer.Width = w;
        if (isEditor)
        {
            System.Windows.Controls.Panel.SetZIndex(over, -1);
            button.ClearValue(FrameworkElement.FocusVisualStyleProperty);
            button.MouseEnter += delegate
            {
                Pointer(button, true, button.IsPressed, true);
            };
            button.MouseLeave += delegate
            {
                Pointer(button, false, false, false);
            };
            button.PreviewMouseLeftButtonDown += delegate
            {
                Pointer(button, true, true, false);
            };
            button.LostMouseCapture += delegate
            {
                Pointer(button, button.IsMouseOver, false, false);
            };
            button.IsEnabledChanged += delegate
            {
                button.Opacity = button.IsEnabled ? 1 : .32;
                Pointer(button, button.IsMouseOver, false, false);
            };
            button.IsVisibleChanged += delegate
            {
                if (!button.IsVisible)
                    Pointer(button, false, false, false);
            };
            button.Click += (s, e) =>
            {
                e.Handled = true;
                cmd();
            };
            Hint(button, name, key);
            return button;
        }
        Action refresh = delegate
        {
            Color target = button.IsPressed ? pressed : button.IsMouseOver ? hover : Colors.Transparent;
            if (SystemParameters.ClientAreaAnimation)
                bg.BeginAnimation(
                    SolidColorBrush.ColorProperty,
                    new ColorAnimation(target, TimeSpan.FromMilliseconds(button.IsPressed ? 55 : 130)));
            else
                bg.Color = target;
            over.BorderThickness = new Thickness(button.IsKeyboardFocused && !button.IsMouseOver ? 1.4 : 0);
            over.BorderBrush = accent;
        };
        button.MouseEnter += delegate
        {
            refresh();
        };
        button.MouseLeave += delegate
        {
            refresh();
        };
        button.IsKeyboardFocusedChanged += delegate
        {
            refresh();
        };
        button.PreviewMouseLeftButtonDown += delegate
        {
            bg.BeginAnimation(SolidColorBrush.ColorProperty, null);
            bg.Color = pressed;
        };
        button.LostMouseCapture += delegate
        {
            refresh();
        };
        button.IsEnabledChanged += delegate
        {
            button.Opacity = button.IsEnabled ? 1 : .32;
        };
        button.Click += (s, e) =>
        {
            e.Handled = true;
            cmd();
        };
        Hint(button, name, key);
        return button;
    }
    public void Active(Button button, bool active)
    {
        var layer = (Grid)button.Content;
        if (layer.Children.Count == 2)
        {
            layer.Children.Add(new Ellipse { Width = 3.2, Height = 3.2, Fill = text,
                                             HorizontalAlignment = HorizontalAlignment.Center,
                                             VerticalAlignment = VerticalAlignment.Bottom,
                                             Margin = new Thickness(0, 0, 0, 2), IsHitTestVisible = false });
        }
        layer.Children[2].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
    }
}
}
