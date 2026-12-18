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
        static void ProductChecks()
        {
            var previous = new byte[1920 * 320 * 4];
            var tail = (byte[])previous.Clone();
            tail[4 * (1920 * 300 + 77)] = 42;
            Require(!ScrollSession.Similar(previous, tail), "narrow text column in final capture");
            var work = new R(-1920, 0, 1920, 1040);
            Require(DockSide(new R(-1920, 14, 52, 52), work) == 1 &&
                        DockSide(new R(-52, 14, 52, 52), work) == 2,
                    "edge handles negative monitors");
            Require(DockSide(new R(-750, 130, 52, 52), work) == 0 &&
                        DockSide(new R(-700, 0, 52, 52), work) == 3 &&
                        DockSide(new R(-710, 988, 52, 52), work) == 4,
                    "edge activation");
            Require(!Uses(Option.Tuck) && !Uses(Option.Recent), "optional features off by default");
            var area = new R(-1750, 60, 850, 680);
            var slot = StripSlot(area, work, 445, 100);
            Require(IntersectsSelection(area, new R(area.Left + 52, area.Top + 15, 22, 20)) &&
                        !IntersectsSelection(area, slot),
                    "occlusion between probes");
            Require(!slot.IntersectsWith(area) && work.Contains(slot), "outside scroll area");
            Require(StripSlot(work, work, 445, 100).IntersectsWith(work), "manual full screen strip");
            var bytes = new byte[256 * 208 * 4];
            for (int i = 0; i < bytes.Length; i += 4)
            {
                bytes[i] = 11;
                bytes[i + 1] = 88;
                bytes[i + 2] = 190;
            }
            var picture = BitmapSource.Create(256, 208, 96, 96, PixelFormats.Bgr32, null, bytes, 256 * 4);
            var rgb = ScrollPixels(picture);
            Require(rgb[3] == 255 && rgb[rgb.Length - 1] == 255, "normalize alpha");
            string temp = null;
            bool sent = DragExport.Transfer(
                picture, data =>
                         {
                             temp = ((string[])data.GetData(DataFormats.FileDrop))[0];
                             Require(data.GetImage() != null && File.Exists(temp), "drag formats");
                             using (var image = new G.Bitmap(temp)) Require(
                                 image.Width == 256 && image.Height == 208 && image.GetPixel(0, 0).R == 190,
                                 "export pixels");
                             return DragDropEffects.None;
                         });
            Require(!sent && !File.Exists(temp), "cancel drag cleanup");
            sent = DragExport.Transfer(picture, data =>
                                                {
                                                    temp = ((string[])data.GetData(DataFormats.FileDrop))[0];
                                                    return DragDropEffects.Copy;
                                                });
            Require(sent && File.Exists(temp), "keep file until transfer");
            using (var hold = File.Open(temp, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                DragExport.Clean();
                Require(File.Exists(temp), "busy drag file");
            }
            DragExport.Clean();
            Require(!File.Exists(temp), "retry cleanup");
            File.WriteAllText(temp, "orphan");
            DragExport.Sweep();
            Require(File.Exists(temp), "recent drag resumed");
            DragExport.Clean();
            Require(!File.Exists(temp), "resumed drag cleanup");
            foreach (var light in new[] { true, false })
            {
                var theme = new Skin(light, true);
                var canvas = new Canvas { Width = 406, Height = 160,
                                          Background = light ? B("#F2F4F6") : B("#16181D") };
                var card = ScrollSession.SampleStrip(theme, picture, rgb);
                Put(canvas, card, 32, 51);
                Render(canvas, 406, 160, light ? "ScrollLight" : "ScrollDark");
                Require(card.ActualWidth <= 356 && card.ActualHeight <= 80, "scroll controls fit");
                int changes = 0;
                var prefs = BehaviorPage(theme,
                                         () =>
                                         {},
                                         (flag, value) =>
                                         {
                                             if (flag == Option.Tuck && value)
                                                 changes++;
                                         });
                Press((Button)((StackPanel)prefs.Child).Children[8]);
                Require(changes == 1, "edge switch");
            }
            BrandIcon();
        }

        // Render the actual lens at each Windows icon size, without a captured desktop.
        static void BrandIcon()
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
            var frames = new List<byte[]>();
            foreach (int size in sizes)
            {
                var lens = Lens(Look.Default);
                var group = new Grid { Width = 42, Height = 42 };
                group.Children.Add(
                    new Ellipse { Margin = new Thickness(2.5),
                                  Fill = Glaze(1.05, "#FFFFFF", "#EBF7FF", "#AEC9E0", "#EEFDFF") });
                group.Children.Add(lens);
                group.Measure(new Size(42, 42));
                group.Arrange(new Rect(0, 0, 42, 42));
                group.UpdateLayout();
                var visual = new DrawingVisual();
                using (var ctx = visual.RenderOpen())
                    ctx.DrawRectangle(new VisualBrush(group), null, new Rect(0, 0, size, size));
                var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                using (var png = new MemoryStream())
                {
                    Encode(bitmap, png);
                    frames.Add(png.ToArray());
                }
            }
            using (var output = new BinaryWriter(File.Create(IO.Combine(home, "MistSnap.ico"))))
            {
                output.Write((short)0);
                output.Write((short)1);
                output.Write((short)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte n = (byte)(sizes[i] % 256);
                    output.Write(n);
                    output.Write(n);
                    output.Write((short)0);
                    output.Write((short)1);
                    output.Write((short)32);
                    output.Write(frames[i].Length);
                    output.Write(offset);
                    offset += frames[i].Length;
                }
                foreach (var frame in frames)
                    output.Write(frame);
            }
            File.WriteAllBytes(IO.Combine(home, "MistSnap.png"), frames[frames.Count - 1]);
        }
    }
}
