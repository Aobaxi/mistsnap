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

    readonly DispatcherTimer edgeDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1250) };
    bool tucked;
    static int DockSide(R bounds, R work)
    {
        if (Math.Abs(bounds.Left - work.Left) <= 2)
            return 1;
        if (Math.Abs(bounds.Right - work.Right) <= 2)
            return 2;
        if (Math.Abs(bounds.Top - work.Top) <= 2)
            return 3;
        if (Math.Abs(bounds.Bottom - work.Bottom) <= 2)
            return 4;
        return 0;
    }
    static Grid EdgeHandle(Skin t, int side)
    {
        bool vertical = side <= 2;
        var mark = new Border { Background = t.text, Width = vertical ? 2 : 14, Height = vertical ? 14 : 2,
                                Opacity = .62, CornerRadius = new CornerRadius(2) };
        var grip = Tile(mark, t.panel, 5);
        grip.Width = vertical ? 10 : 28;
        grip.Height = vertical ? 28 : 10;
        grip.BorderBrush = t.line;
        grip.BorderThickness = new Thickness(1);
        grip.HorizontalAlignment = side == 1   ? HorizontalAlignment.Left
                                   : side == 2 ? HorizontalAlignment.Right
                                               : HorizontalAlignment.Center;
        grip.VerticalAlignment = side == 3   ? VerticalAlignment.Top
                                 : side == 4 ? VerticalAlignment.Bottom
                                             : VerticalAlignment.Center;
        var root = new Grid();
        root.Children.Add(grip);
        return root;
    }
    void WakeEdge()
    {
        edgeDelay.Stop();
        if (tucked)
        {
            tucked = false;
            Content = orb;
            Fade(orb, 0.4, look.OpacityPercent / 100.0, 145);
        }
        if (Uses(Option.Tuck) && !active && menu == null && !IsMouseOver && !hiddenForFullScreen)
            edgeDelay.Start();
    }
    void AttachEdge()
    {
        edgeDelay.Tick += delegate
        {
            edgeDelay.Stop();
            if (!IsVisible || active || menu != null || tucked || IsMouseOver || IsMouseCaptured ||
                hiddenForFullScreen || !Uses(Option.Tuck))
                return;
            var p = new G.Point((int)Math.Round(Left * scale), (int)Math.Round(Top * scale));
            var monitor = F.Screen.FromPoint(
                new G.Point(p.X + (int)(Width * scale / 2), p.Y + (int)(Height * scale / 2)));
            var side =
                DockSide(new R(p.X, p.Y, (int)Math.Round(Width * scale), (int)Math.Round(Height * scale)),
                         monitor.WorkingArea);
            if (side == 0)
                return;
            // Keep the HWND in the same monitor. Transparent pixels pass through.
            idle.Stop();
            tucked = true;
            var tab = EdgeHandle(new Skin(Light(), true), side);
            Content = tab;
            Fade(tab, .3, 1, 155);
        };
        Closed += delegate
        {
            edgeDelay.Stop();
        };
    }
}
