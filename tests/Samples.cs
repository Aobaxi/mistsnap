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

    // Public screenshots use the actual WPF controls on a deterministic, synthetic
    // desktop. This code is included in the test assembly only.
    partial class Shot
    {
        static BitmapSource Landscape(int width, int height)
        {
            var art = new DrawingVisual();
            var rand = new Random(26);
            using (var g = art.RenderOpen())
            {
                g.PushTransform(new ScaleTransform(width / 920.0, height / 486.0));
                var sky =
                    new LinearGradientBrush { StartPoint = new Point(.12, 0), EndPoint = new Point(.19, 1) };
                sky.GradientStops.Add(new GradientStop(Tint("#436C95"), 0));
                sky.GradientStops.Add(new GradientStop(Tint("#A7CBD6"), .33));
                sky.GradientStops.Add(new GradientStop(Tint("#F5C9AC"), .60));
                sky.GradientStops.Add(new GradientStop(Tint("#E39587"), .83));
                sky.GradientStops.Add(new GradientStop(Tint("#DE878B"), 1));
                g.DrawRectangle(sky, null, new Rect(0, 0, 920, 486));
                var glow = new RadialGradientBrush(Tint("#BFFFF2CE"), Tint("#00FFE6C8"));
                g.DrawEllipse(glow, null, new Point(631, 196), 180, 180);
                g.DrawEllipse(B("#FFFFF2DA"), null, new Point(631, 196), 37, 37);
                for (int n = 0; n < 58; n++)
                {
                    var pos = new Point(rand.Next(0, 900), rand.Next(118, 276));
                    g.DrawEllipse(B("#11FFFCE4"), null, pos, rand.Next(19, 147), rand.Next(1, 5) * .43);
                }
                double[] heights = { 258, 270, 298, 320, 357, 412, 458 };
                string[] colors = { "#C9B2AF", "#9A9FB0", "#788BA5", "#4E7590",
                                    "#365D76", "#1E4156", "#112F43" };
                for (int j = 0; j < heights.Length; j++)
                {
                    double a = rand.NextDouble() * 7, b = rand.NextDouble() * 5;
                    var hill = new StreamGeometry();
                    using (var c = hill.Open())
                    {
                        c.BeginFigure(new Point(-2, 488), true, true);
                        for (int i = -2; i <= 923; i++)
                        {
                            double u = i / 920.0;
                            double y = heights[j] + 31 * Math.Sin(i * .009 + a) +
                                       18 * Math.Sin(i * .017 + b) + 4 * Math.Sin(i * .064 + b) +
                                       2 * Math.Cos(i * .19 + a) + 1.7 * Math.Sin(i * .36 + b) -
                                       Math.Pow(Math.Abs(u - .58), 2) * (225 + j * 10);
                            if (j >= 4)
                                y -= rand.NextDouble() * (j - 3) * 1.8;
                            c.LineTo(new Point(i, y), true, false);
                        }
                        c.LineTo(new Point(923, 488), true, false);
                    }
                    g.DrawGeometry(
                        new LinearGradientBrush(Tint(colors[j]), Tint(j < 4 ? "#F1C3AF" : "#284C66"), 90),
                        null, hill);
                }
                for (int i = 0; i < 6; i++)
                {
                    double x = 305 + i * 18, y = 169 - 5 * i + Math.Sin(i) * 10;
                    var pen = new Pen(B("#9425435A"), 1.2);
                    g.DrawLine(pen, new Point(x, y), new Point(x + 5, y + 2.5));
                    g.DrawLine(pen, new Point(x + 5, y + 2.5), new Point(x + 10, y - 1));
                }
                g.Pop();
            }
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(art);
            bitmap.Freeze();
            return bitmap;
        }
        static void PublicSamples()
        {
            var backdrop = Landscape(1840, 972);
            var sample = new Shot(backdrop, new R(0, 0, 1840, 972), 2, false, true);
            sample.box = new Rect(104, 76, 712, 302);
            sample.Draw();
            Render(sample.root, 920, 486, "Capture");
            var desk = new Canvas { Width = 770, Height = 414 };
            Put(desk,
                new Image { Source = backdrop, Width = 770, Height = 414, Stretch = Stretch.UniformToFill },
                0, 0);
            var main = new Mist();
            main.shortcut.Id = 91;
            var left = new Skin(true, true);
            var right = new Skin(false, true);
            Put(desk, Lens(Look.Default), 62, 81);
            Put(desk,
                main.MenuBody(left, new R(0, 0, 1920, 1080), false,
                              (a, b) =>
                              {},
                              () =>
                              {},
                              v =>
                              {},
                              v =>
                              {}),
                112, 70);
            Put(desk,
                Styles(right, Look.Default,
                       () =>
                       {},
                       (style, save) =>
                       {},
                       () =>
                       {}),
                410, 26);
            Render(desk, 770, 414, "Settings");
        }
    }
}
