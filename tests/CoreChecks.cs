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
        static bool SystemTests
        {
            get {
                return Environment.GetEnvironmentVariable("MISTSNAP_SYSTEM_TESTS") == "1";
            }
        }
        public static string Check()
        {
            byte[] data = new byte[400 * 300 * 4];
            var b = BitmapSource.Create(400, 300, 96, 96, PixelFormats.Bgr32, null, data, 1600);
            var w = new Shot(b, new R(0, 0, 400, 300), 1.25, false);
            w.box = new Rect(32, 24, 120, 80);
            w.Draw();
            var clean = w.Result();
            if (clean.PixelWidth != 150 || clean.PixelHeight != 100)
                throw new Exception("crop");
            Put(w.ink, new Rectangle { Width = 16, Height = 16, Fill = Brushes.Red }, 48, 40);
            var r = w.Result();
            byte[] px = new byte[60000];
            r.CopyPixels(px, 600, 0);
            if (px[25 * 600 + 25 * 4 + 2] != 255 || px[5 * 600 + 5 * 4 + 2] != 0)
                throw new Exception("overlay");
            using (var ms = new MemoryStream())
            {
                Encode(r, ms);
                ms.Position = 0;
                using (var img = new G.Bitmap(ms))
                {
                    if (img.GetPixel(25, 25).R != 255)
                        throw new Exception("png");
                }
            }
            w.Undo();
            if (w.ink.Children.Count != 0)
                throw new Exception("undo");
            w.Select(3);
            w.Draw();
            if (w.status.Text.Contains("双击"))
                throw new Exception("hint");
            w.Select(0);
            w.Draw();
            if (!w.status.Text.Contains("双击"))
                throw new Exception("hint");
            var tmp = IO.Combine(IO.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
            WritePng(tmp, r);
            var before = File.ReadAllBytes(tmp);
            try
            {
                WritePng(tmp, null);
            }
            catch
            {
            }
            if (!System.Linq.Enumerable.SequenceEqual(before, File.ReadAllBytes(tmp)))
                throw new Exception("save");
            File.Delete(tmp);
            CheckGameMode();
            CheckUI();
            CheckTray();
            ProductChecks();
            StitchTests.Run();
            PublicSamples();
            return "PASS tray, scroll, export, edge, game mode, shortcuts, privacy, recents, capture, settings, " +
                   "editor. " +
                   (SystemTests ? "Native integration and OCR passed."
                                : "Native registration and OCR skipped.");
        }
    }
    static void Test()
    {
        try
        {
            File.WriteAllText(IO.Combine(home, "ui-test.txt"), Shot.Check());
        }
        catch (Exception e)
        {
            File.WriteAllText(IO.Combine(home, "ui-test.txt"), e.ToString());
            Environment.ExitCode = 1;
        }
    }
}
