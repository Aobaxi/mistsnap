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
        static void Require(bool ok, string what)
        {
            if (!ok)
                throw new Exception(what);
        }
        static void Render(FrameworkElement view, int w, int h, string file)
        {
            view.Measure(new Size(w, h));
            view.Arrange(new Rect(0, 0, w, h));
            view.UpdateLayout();
            var bmp = new RenderTargetBitmap(w * 2, h * 2, 192, 192, PixelFormats.Pbgra32);
            bmp.Render(view);
            using (var output = File.Create(IO.Combine(home, file + ".png"))) Encode(bmp, output);
        }
        static void Press(Button b)
        {
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void CheckLook(Skin t, bool day, string variant)
        {
            var sample = Look.Default;
            int commits = 0, reloads = 0;
            bool back = false;
            var editor = Styles(t, sample, () => back = true,
                                (v, saved) =>
                                {
                                    sample = v;
                                    if (saved)
                                        commits++;
                                },
                                () => reloads++);
            var fields = ((StackPanel)editor.Child).Children;
            var paper =
                new Canvas { Background = day ? B("#EEF0F3") : B("#131416"), Width = 246, Height = 396 };
            Put(paper, editor, 20, 17);
            Render(paper, 246, 396, "Appearance" + variant);
            Require(editor.ActualWidth <= 208 && editor.ActualHeight <= 365,
                    "appearance size " + editor.ActualHeight);
            Press((Button)((StackPanel)fields[3]).Children[2]);
            Press((Button)((StackPanel)fields[6]).Children[4]);
            Press((Button)((StackPanel)fields[7]).Children[3]);
            Press((Button)((StackPanel)fields[9]).Children[1]);
            Require(sample.Theme == 2 && sample.Hue == 4 && sample.Symbol == 3 && sample.Finish == 1 &&
                        reloads == 4,
                    "style choices");
            var size = (Rail)fields[12];
            var alpha = (Rail)fields[14];
            size.Set(64, false);
            Require(sample.Size == 64 && commits == 4, "size preview");
            size.Set(58, true);
            alpha.Set(54, true);
            Require(sample.Size == 58 && sample.OpacityPercent == 54 && commits == 6, "size save");
            var file = IO.Combine(IO.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                Look.Default.Write(file);
                sample.Write(file);
                Require(Look.Load(file).Encode() == sample.Encode() &&
                            Look.Load(file + ".bak").Encode() == Look.Default.Encode(),
                        "saved appearance");
                File.WriteAllText(file, "1,0,999");
                Require(Look.Load(file).Equals(Look.Default), "invalid recovery");
            }
            finally
            {
                File.Delete(file);
                File.Delete(file + ".bak");
            }
            var header = (Grid)fields[0];
            Press((Button)header.Children[1]);
            Require(sample.Equals(Look.Default), "reset");
            Press((Button)((StackPanel)header.Children[0]).Children[0]);
            Require(back, "back");
            Look recovered = Look.Default;
            var bad = Styles(t, recovered,
                             () =>
                             {},
                             (v, commit) =>
                             {
                                 if (commit)
                                     throw new IOException("test");
                                 recovered = v;
                             },
                             () =>
                             {});
            var sliders = ((StackPanel)bad.Child).Children;
            var rail = (Rail)sliders[12];
            rail.Set(58, false);
            rail.Set(58, true);
            Require(rail.Value == 42 && recovered.Size == 42 &&
                        ((TextBlock)((Grid)sliders[11]).Children[1]).Text == "42",
                    "revert unsaved size");
            var restore = look;
            try
            {
                var m = new Mist();
                m.scale = 1.25;
                var work = F.Screen.PrimaryScreen.WorkingArea;
                var pos = new G.Point(work.Right - 35, work.Bottom - 35);
                foreach (int edge in new[] { 28, 64, 28 })
                {
                    var v = Look.Default;
                    v.Size = edge;
                    m.ApplyAppearance(v, false);
                    m.Place(pos.X, pos.Y, true, true);
                    int extent = (int)Math.Ceiling(edge * 1.25);
                    Require(Math.Abs(m.Left * 1.25 - (work.Right - extent)) < .5 &&
                                Math.Abs(m.Top * 1.25 - (work.Bottom - extent)) < .5,
                            "edge zoom");
                }
            }
            finally
            {
                look = restore;
            }
            var plate = new Canvas { Width = 320, Height = 168 };
            Brush[] surfaces = { Brushes.White, B("#171B22"),
                                 Glaze(.86, "#E28754", "#EC9088", "#876BCB", "#2D67AF"),
                                 Glaze(.41, "#10151B", "#222B36", "#FFFFFF", "#FBFBFB") };
            for (int i = 0; i < 4; i++)
            {
                Put(plate, new Rectangle { Width = 80, Height = 168, Fill = surfaces[i] }, 80 * i, 0);
                int y = 0;
                foreach (int d in new[] { 28, 42, 64 })
                {
                    var v = Look.Default;
                    v.Size = d;
                    var l = Lens(v);
                    Put(plate, l, 80 * i + (80 - d) / 2, y + (d == 28 ? 7 : 6));
                    y += d + 11;
                }
            }
            if (day)
                Render(plate, 320, 168, "DefaultLens");
            var examples = new Canvas { Width = 384, Height = 180,
                                        Background = day ? Glaze(.16, "#F2F5F7", "#E0E8F1", "#DEE0E6")
                                                         : Glaze(.16, "#222634", "#181C21", "#363645") };
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 6; i++)
                {
                    var v = Look.Default;
                    v.Symbol = i;
                    v.Hue = i;
                    v.Finish = j;
                    Put(examples, Lens(v), 11 + i * 64, 9 + j * 60);
                }
            Render(examples, 384, 180, "Icons" + variant);
            for (int i = 0; i < 3; i++)
            {
                var v = Look.Default;
                v.Hue = 6;
                v.Finish = i;
                v.Size = i == 0 ? 28 : 64;
                var lens = Lens(v);
                lens.Measure(new Size(90, 90));
                Require(Math.Abs(lens.DesiredSize.Width - v.Size) < 1, "button size");
            }
        }
        static void CheckBehavior(Skin t, bool day, BitmapSource input)
        {
            var desktop = new R(-1152, 0, 1152, 800);
            var p = new G.Point(-49, 5);
            Require(Dock(p, 44, desktop, 10) == new G.Point(-44, 0), "snap negative coordinates");
            Require(Dock(new G.Point(-100, 40), 44, desktop, 10) == new G.Point(-100, 40), "free drag");
            Require(Covers(desktop, desktop) && !Covers(new R(-1152, 0, 1152, 760), desktop) &&
                        !Covers(new R(0, 0, 1920, 1080), desktop),
                    "fullscreen bounds");
            var file = IO.Combine(IO.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                WriteOptions(file, Standard);
                WriteOptions(file, Option.Fade | Option.Snap);
                Require(ReadOptions(file) == (Option.Fade | Option.Snap) &&
                            ReadOptions(file + ".bak") == Standard,
                        "options");
            }
            finally
            {
                File.Delete(file);
                File.Delete(file + ".bak");
            }
            var target = new Shot(input, new R(-1250, 0, 1250, 800), 1.25, false, day);
            target.windows = new List<R> { new R(-1125, 125, 500, 250), new R(-1250, 0, 1250, 800) };
            target.HoverWindow(new Point(150, 140));
            Require(target.pending == new Rect(100, 100, 400, 200) && target.box.Width == 0, "hover target");
            target.a = new Point(150, 140);
            target.TraceSelection(new Point(301, 350));
            target.TraceSelection(target.a);
            target.ResolveClick();
            Require(target.box.Width == 0, "drag back must not select a window");
            target.passedThreshold = false;
            target.TraceSelection(target.a);
            target.ResolveClick();
            Require(target.box == target.pending, "single click selects window");
            Require(OnDisplay(desktop, desktop) && !OnDisplay(new R(0, 0, 1920, 1080), desktop),
                    "multi monitor work");
            var clean = new Shot(input, new R(-1250, 0, 1250, 800), 1.25, false, day);
            clean.TryPrepare(r =>
                             { throw new InvalidOperationException(); });
            Require(clean.windows == null && clean.pending.Width == 0 && clean.status.Text.Length > 0,
                    "window enumeration fallback");
            clean.a = new Point(100, 100);
            clean.TraceSelection(new Point(250, 200));
            clean.ResolveClick();
            Require(clean.box.Width == 150, "manual selection after failure");
            target.box = target.pending;
            target.Nudge(1, -1, false);
            target.Nudge(-10, 10, true);
            var pos = target.Pixels(target.box);
            Require(pos.X == 126 && pos.Y == 124 && pos.Width == 490 && pos.Height == 260, "pixel precision");
            var state = Standard;
            bool back = false;
            var panel =
                BehaviorPage(t, () => back = true, (flag, on) => state = on ? state | flag : state & ~flag);
            var preview =
                new Canvas { Background = day ? B("#F0F1F3") : B("#17181B"), Width = 246, Height = 378 };
            Put(preview, panel, 20, 17);
            Render(preview, 246, 378, day ? "BehaviorLight" : "BehaviorDark");
            var col = (StackPanel)panel.Child;
            for (int i = 4; i < 8; i++)
                Press((Button)col.Children[i]);
            Press((Button)((StackPanel)col.Children[0]).Children[0]);
            Require(state == Option.Fade && back, "behavior toggles");
            if (day && SystemTests)
            {
                var actual = WindowsOn(F.SystemInformation.VirtualScreen);
                Require(actual != null, "win32 enumeration");
                using (var image = new G.Bitmap(680, 120))
                {
                    using (var graphics = G.Graphics.FromImage(image)) using (
                        var font = new G.Font("Microsoft YaHei UI", 30))
                    {
                        graphics.Clear(G.Color.White);
                        graphics.DrawString("浮光截图 MistSnap 2026", font, G.Brushes.Black, 12, 10);
                    }
                    var bits = image.LockBits(new R(0, 0, 680, 120), G.Imaging.ImageLockMode.ReadOnly,
                                              image.PixelFormat);
                    var b = BitmapSource.Create(680, 120, 96, 96, PixelFormats.Bgr32, null, bits.Scan0,
                                                bits.Stride * 120, bits.Stride);
                    image.UnlockBits(bits);
                    int width, height;
                    var buffer = OcrPixels(b, out width, out height);
                    var text = System.Threading.Tasks.Task.Run(() => Reader.Read(buffer, width, height))
                                   .GetAwaiter()
                                   .GetResult();
                    Require(text.Replace(" ", "") == "浮光截图MistSnap2026", "OCR " + text);
                }
            }
        }
        static void CheckRecent(Skin t, bool day, BitmapSource input)
        {
            var before = behavior;
            try
            {
                ActivateOptions(Standard);
                Recent.Add(input);
                Require(Recent.Items.Count == 0, "default private");
                var settings =
                    BehaviorPage(t,
                                 () =>
                                 {},
                                 (flag, on) => ActivateOptions(on ? behavior | flag : behavior & ~flag));
                var toggle = Setting(settings, "临时截图历史");
                Press(toggle);
                Require(Uses(Option.Recent), "enable history");
                var recentFile = IO.Combine(IO.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
                try
                {
                    WriteOptions(recentFile, behavior);
                    Require(ReadOptions(recentFile) == behavior, "explicit history setting");
                    WriteOptions(recentFile, Standard);
                    Require(ReadOptions(recentFile + ".bak") == behavior, "stored backup");
                    File.Delete(recentFile);
                    Require(ReadOptions(recentFile) == Standard, "private fallback");
                }
                finally
                {
                    File.Delete(recentFile);
                    File.Delete(recentFile + ".bak");
                }
                var testShot =
                    new Shot(input, new R(0, 0, input.PixelWidth, input.PixelHeight), 1, false, day);
                testShot.Full(testShot.screenArea);
                testShot.writeImage = b =>
                { throw new IOException("clipboard unavailable"); };
                testShot.Copy();
                Require(Recent.Items.Count == 0, "no history on failed output");
                testShot.Finish();
                Require(Recent.Items.Count == 0, "no history on finish");
                var capture = new Shot(input, testShot.screenArea, 1, false, day);
                capture.Full(capture.screenArea);
                capture.writeImage = b =>
                {};
                capture.Copy();
                Require(Recent.Items.Count == 1, "only successful output in history");
                var old = Recent.Items[0];
                for (int i = 0; i < 6; i++)
                    Recent.Add(new CroppedBitmap(
                        input, new Int32Rect(0, 0, input.PixelWidth - i, input.PixelHeight)));
                Require(Recent.Items.Count == 6 && Array.TrueForAll(old.Png, v => v == 0), "recent eviction");
                int reloads = 0;
                BitmapSource copied = null;
                var page = RecentPage(t,
                                      () =>
                                      {},
                                      () => reloads++, value => copied = value);
                var backdrop =
                    new Canvas { Width = 246, Height = 388, Background = day ? B("#F0F1F3") : B("#17181B") };
                Put(backdrop, page, 20, 16);
                Render(backdrop, 246, 388, day ? "RecentLight" : "RecentDark");
                Require(page.ActualWidth <= 208 && page.ActualHeight <= 360,
                        "recent dimensions " + page.ActualHeight);
                var list = (StackPanel)page.Child;
                var top = (StackPanel)list.Children[2];
                Press((Button)top.Children[0]);
                Require(copied != null && copied.PixelWidth == input.PixelWidth - 5 &&
                            copied.PixelHeight == input.PixelHeight,
                        "history crop");
                int cw, ch;
                var fromHistory = OcrPixels(copied, out cw, out ch);
                var expected =
                    OcrPixels(new CroppedBitmap(input, new Int32Rect(0, 0, cw, ch)), out cw, out ch);
                Require(System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(
                            fromHistory, expected),
                        "history matches masked export");
                Press((Button)top.Children[2]);
                Require(Recent.Items.Count == 5 && reloads == 1, "forget");
                var clear = (Button)((Grid)list.Children[0]).Children[1];
                Press(clear);
                Require(Recent.Items.Count == 5, "confirm clear");
                Press(clear);
                Require(Recent.Items.Count == 0 && reloads == 2, "clear");
                Recent.Add(input);
                Press(toggle);
                Require(!Uses(Option.Recent) && Recent.Items.Count == 0, "disable clears");
                bool opened = false;
                ActivateOptions(Standard | Option.Recent);
                Recent.Add(input);
                var failing = BehaviorPage(t,
                                           () =>
                                           {},
                                           (flag, on) => ChangeOption(flag, on,
                                                                      next =>
                                                                      { throw new IOException("test"); }));
                var off = Setting(failing, "临时截图历史");
                Press(off);
                Recent.Add(input);
                Require(!Uses(Option.Recent) && Recent.Items.Count == 0 &&
                            AutomationProperties.GetItemStatus(off) == "关闭",
                        "stop on failed write");
                Press(off);
                Require(!Uses(Option.Recent) && AutomationProperties.GetItemStatus(off) == "关闭",
                        "failed enable");
                ActivateOptions(Standard | Option.Recent);
                var menu = new Mist().MenuBody(t, new R(0, 0, 1920, 1080), false,
                                               (sec, all) =>
                                               {},
                                               () =>
                                               {},
                                               v =>
                                               {},
                                               v =>
                                               {},
                                               () =>
                                               {},
                                               () =>
                                               {},
                                               () => opened = true);
                Press((Button)((StackPanel)menu.Child).Children[7]);
                Require(opened, "recent page link");
            }
            finally
            {
                Recent.Clear();
                behavior = before;
            }
        }
        static void CheckPrivacy(Skin t, bool day)
        {
            var parsed = new List<Rect>();
            var map = new List<Rect>();
            string run = "example@demo.test 138-0000-0000 1234567812345678 12345678901234567X 2026";
            for (int i = 0; i < run.Length; i++)
                map.Add(new Rect(i * 10, 10, 10, 15));
            Reader.MatchRun(run, map, parsed);
            Require(parsed.Count == 4 && parsed[0].Width == 170 && parsed[1].X == 180, "private patterns");
            Require(MaskBounds(new Rect(0, 0, 10, 10), new Int32Rect(16, 8, 600, 200), 300, 100) ==
                        new Int32Rect(16, 8, 26, 26),
                    "scaled bounds");
            BitmapSource src;
            using (var pic = new G.Bitmap(900, 380))
            {
                using (var graphics =
                           G.Graphics.FromImage(pic)) using (var font = new G.Font("Microsoft YaHei UI", 28))
                {
                    graphics.Clear(G.Color.White);
                    graphics.DrawString("138 0000 0000", font, G.Brushes.Black, 100, 83);
                    graphics.DrawString("demo@example.com", font, G.Brushes.Black, 100, 158);
                }
                var bits =
                    pic.LockBits(new R(0, 0, 900, 380), G.Imaging.ImageLockMode.ReadOnly, pic.PixelFormat);
                src = BitmapSource.Create(900, 380, 96, 96, PixelFormats.Bgr32, null, bits.Scan0,
                                          bits.Stride * 380, bits.Stride);
                pic.UnlockBits(bits);
            }
            var shot = new Shot(src, new R(0, 0, 900, 380), 1.25, true, day);
            shot.box = new Rect(32, 40, 656, 160);
            shot.Change(5);
            shot.custom = new Point(40, 186);
            shot.box = new Rect(32, 40, 656, 135);
            shot.Select(5);
            shot.Draw();
            Render(shot.root, 720, 304, day ? "MaskEntryLight" : "MaskEntryDark");
            var choices = (StackPanel)shot.options.Child;
            var entry = (Button)choices.Children[choices.Children.Count - 1];
            var tap = entry.TranslatePoint(new Point(40, 15), shot.root);
            var result = VisualTreeHelper.HitTest(shot.root, tap);
            Require(AutomationProperties.GetName(entry).Contains("手机号") && result != null &&
                        entry.IsAncestorOf(result.VisualHit),
                    "mask entry hit");
            shot.custom = null;
            shot.box = new Rect(32, 40, 656, 160);
            shot.Draw();
            int w, h;
            var data = OcrPixels(shot.Result(), out w, out h);
            var hits = new List<Rect>();
            if (SystemTests)
                System.Threading.Tasks.Task.Run(() => Reader.Read(data, w, h, hits)).GetAwaiter().GetResult();
            else
            {
                hits.Add(new Rect(68, 43, 328, 43));
                hits.Add(new Rect(64, 121, 480, 45));
            }
            Require(hits.Count == 2 && hits[0].Top < hits[1].Top, "OCR mask boxes " + hits.Count);
            int writes = 0;
            shot.writeImage = b => writes++;
            shot.BeginReview(hits, w, h);
            shot.Copy();
            Require(!shot.quick && shot.busy && writes == 0 && shot.ink.Children.Count == 0,
                    "review isolation");
            var original = shot.suggestions[0];
            var origin = new Point(original.Pixels.X / shot.k + 4, original.Pixels.Y / shot.k + 4);
            shot.StartDraft(origin, original);
            shot.FinishDraft(origin);
            Require(!original.Selected && shot.suggestions.Count == 2, "tap toggles only on release");
            shot.StartDraft(origin, original);
            shot.FinishDraft(origin);
            Require(original.Selected, "reselect");
            shot.StartDraft(origin, original);
            shot.TrackDraft(new Point(550, 130));
            shot.FinishDraft(origin);
            Require(original.Selected && shot.suggestions.Count == 2, "returning drag is not a click");
            shot.StartDraft(origin, original);
            shot.FinishDraft(new Point(550, 130));
            Require(original.Selected && shot.suggestions.Count == 3 && shot.suggestions[2].Selected,
                    "drag from mask must not unmask");
            shot.StartDraft(origin, original);
            shot.DropDraft();
            Require(original.Selected, "capture loss");
            shot.EndReview(false);
            Require(!shot.busy && shot.review == null && shot.ink.Children.Count == 0, "cancel");
            shot.BeginReview(hits, w, h);
            var rect = shot.suggestions[0].Pixels;
            shot.ToggleMask(shot.suggestions[1]);
            shot.ToggleMask(shot.suggestions[0]);
            Require(!shot.applyMasks.IsEnabled, "empty disabled");
            shot.ToggleMask(shot.suggestions[0]);
            Render(shot.root, 720, 304, day ? "PrivacyLight" : "PrivacyDark");
            var pt = shot.applyMasks.TranslatePoint(new Point(25, 15), shot.root);
            var target = VisualTreeHelper.HitTest(shot.root, pt);
            Require(target != null && shot.applyMasks.IsAncestorOf(target.VisualHit), "review apply hit");
            Require(VisualTreeHelper.HitTest(shot.root, new Point(600, 100)).VisualHit == shot.review,
                    "free drag surface");
            Press(shot.applyMasks);
            Require(shot.ink.Children.Count == 1 && !shot.busy &&
                        ((MaskLayer)shot.ink.Children[0]).Areas.Count == 1,
                    "apply");
            int left = rect.X - 40, top = rect.Y - 50;
            byte[] masked = OcrPixels(shot.Result(), out w, out h);
            Require(left > 0 && top > 0 && rect.Width > 180, "mask extent");
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    if (x >= left && x < left + rect.Width && y >= top && y < top + rect.Height)
                        Require(masked[i] == 27 && masked[i + 1] == 24 && masked[i + 2] == 23 &&
                                    masked[i + 3] == 255,
                                "opaque coverage");
                    else if (data[i] != masked[i] || data[i + 1] != masked[i + 1] ||
                             data[i + 2] != masked[i + 2] || data[i + 3] != masked[i + 3])
                        throw new Exception("unselected content at " + x + "," + y +
                                            " outside mask " + rect);
                }

            // Simulate preview rounding at fractional display scales. The preview
            // must never change the exported pixels, even with other marks.
            var preview = (MaskLayer)shot.ink.Children[0];
            var annotation = new Rectangle { Width = 12, Height = 12, Fill = Brushes.Red };
            Put(shot.ink, annotation, 42, 48);
            var annotated = OcrPixels(shot.Result(), out w, out h);
            Require(annotated[(16 * w + 18) * 4 + 2] == 255 && annotated[(16 * w + 18) * 4] == 0,
                    "annotation beside mask");
            preview.RenderTransform = new TranslateTransform(-0.6, 0.4);
            var rounded = OcrPixels(shot.Result(), out w, out h);
            Require(System.Linq.Enumerable.SequenceEqual(annotated, rounded), "mask preview leaked into export");
            Require(preview.Opacity == 1, "export restores preview");
            preview.RenderTransform = Transform.Identity;
            shot.ink.Children.Remove(annotation);
            shot.Undo();
            Require(shot.ink.Children.Count == 0 &&
                        OcrPixels(shot.Result(), out w, out h)[(top * w + left) * 4] == 255,
                    "undo masks");
            shot.Redo();
            Require(shot.ink.Children.Count == 1, "redo masks");
            CheckRecent(t, day, shot.Result());
            shot.BeginReview(new List<Rect>(), 1, 1, true);
            Require(!shot.applyMasks.IsEnabled && shot.busy, "manual fallback");
            shot.AddManual(new Rect(20, 20, 43.3, 30.6));
            shot.AddManual(new Rect(50, 90, 50, 50));
            Press(shot.applyMasks);
            var group = (MaskLayer)shot.ink.Children[1];
            Require(group.Areas.Count == 2 && group.Areas[0] == new Int32Rect(40, 50, 40, 14),
                    "manual clipping and rounding");
            shot.Undo();
            Require(shot.ink.Children.Count == 1, "undo group");
            shot.Redo();
            shot.Reset();
            Require(!shot.quick && writes == 0, "no automatic copying on reselection");
        }
        static void CheckShortcuts(Skin t, bool day, BitmapSource image)
        {
            var test = new Mist();
            var s = test.shortcut;
            int requests = 0;
            var ids = new HashSet<int>();
            string config = "", path = IO.Combine(IO.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
            s.Claim = (id, key) =>
            {
                requests++;
                return key.Vk != 0x41 && ids.Add(id);
            };
            s.Release = id =>
            {
                Require(ids.Remove(id), "unregister owned id");
                return true;
            };
            s.Save = val => config = val;
            s.Start("invalid");
            Require(s.Name == "Ctrl + Alt + S" && !s.Direct && s.Live, "default binding");
            Require(s.Accepts(91, 0x530003) && s.Accepts(91, 0x534003) && !s.Accepts(91, 0x410001) &&
                        !s.Accepts(92, 0x530003),
                    "hotkey message routing");
            bool opened = false, back = false;
            var pref = BehaviorPage(t,
                                    () =>
                                    {},
                                    (flag, on) =>
                                    {},
                                    () => opened = true, s.Name);
            Press((Button)((StackPanel)pref.Child).Children[2]);
            Require(opened, "shortcut link");
            var page = test.ShortcutPage(t, () => back = true);
            var editor = test.keyEditor;
            var stack = (StackPanel)page.Child;
            var sample =
                new Canvas { Width = 246, Height = 194, Background = day ? B("#F0F1F3") : B("#17181B") };
            Put(sample, page, 20, 15);
            Render(sample, 246, 194, day ? "ShortcutsLight" : "ShortcutsDark");
            Require(page.ActualHeight <= 196 && page.ActualWidth <= 208, "key page " + page.ActualHeight);
            Press(editor.Field);
            Require(editor.Editing && test.CaptureOwnShortcut() && editor.Pending.Same(StandardKey),
                    "own shortcut in field");
            editor.Input(0, 27, false, false);
            Require(!editor.Editing && !test.CaptureOwnShortcut() && config == "", "escape");
            Press(editor.Field);
            editor.Input(2, 17, false, false);
            Require(editor.Pending == null, "modifier only");
            editor.Input(1, 65, false, false);
            editor.Apply();
            Require(s.Current.Same(StandardKey) && s.Id == 91 && ids.Count == 1 && editor.Editing &&
                        s.Notice == "",
                    "reject busy hotkey");
            editor.Input(2, 17, false, false);
            editor.Apply();
            Require(editor.Pending == null && s.Id == 91 && config == "",
                    "new modifier cancels stale candidate");
            editor.Input(6, 75, false, false);
            editor.Input(2, 16, true, false);
            Require(editor.Pending.Name == "Ctrl + Shift + K" && s.Id == 91 && config == "", "preview only");
            Render(sample, 246, 194, day ? "ShortcutEditLight" : "ShortcutEditDark");
            var actions = (Grid)stack.Children[5];
            Press((Button)((StackPanel)actions.Children[1]).Children[2]);
            Require(!editor.Editing && s.Name == "Ctrl + Shift + K" && s.Accepts(92, 0x4b0006) &&
                        !s.Accepts(91, 0x530003) && ids.Count == 1,
                    "custom capture");
            int count = requests;
            Press((Button)actions.Children[0]);
            Require(s.Direct && requests == count && config == "v2|6|75|1", "direct capture setting");
            Press(editor.Field);
            editor.Input(0, 118, false, false);
            editor.Input(0, 13, false, false);
            Require(s.Name == "F7" && s.Direct && s.Id == 91 && !editor.Editing, "single key");
            Press(editor.Field);
            editor.Input(0, 44, true, false);
            Require(editor.Pending.Name == "PrtSc", "print screen release");
            editor.Cancel();
            var header = (Grid)stack.Children[0];
            Press((Button)header.Children[1]);
            Require(editor.Pending.Same(StandardKey) && s.Name == "F7", "restore staged");
            editor.Cancel();
            Press((Button)((StackPanel)header.Children[0]).Children[0]);
            Require(back, "keys back");
            var resume = s.PauseForEditor();
            Require(!s.Live && ids.Count == 0, "editor has key");
            resume();
            Require(s.Live && s.Name == "F7" && s.Direct && ids.Count == 1, "reclaim after editor");
            s.Save = val =>
            { throw new IOException(); };
            Require(!s.Choose(new Binding(0, 120), false) && ids.Count == 1 && ids.Contains(91) &&
                        s.Name == "F7" && s.Direct,
                    "keep registration on write error");
            s.Stop();
            Require(ids.Count == 0 && !s.Live, "release binding");
            try
            {
                SaveKey(path, config);
                var restored = new ShortcutState { Claim = s.Claim, Release = s.Release };
                restored.Start(File.ReadAllText(path));
                Require(restored.Name == "F7" && restored.Direct, "hotkey persistence");
                restored.Stop();
                SaveKey(path, "Alt+A|1");
                Require(File.ReadAllText(path + ".bak") == config, "hotkey config backup");
                restored.Start(File.ReadAllText(path));
                Require(restored.Current.Same(StandardKey) && restored.Live && !restored.Direct,
                        "startup fallback is not direct");
                restored.Stop();
                SaveKey(path, "v2|6|75|1");
                restored.Start(File.ReadAllText(path));
                Require(restored.Name == "Ctrl + Shift + K" && restored.Direct, "custom persistence");
                restored.Stop();
                bool enabled;
                Require(ReadBinding("F9|1", out enabled).Vk == 120 && enabled &&
                            ReadBinding("v2|99|999|1", out enabled).Same(StandardKey) && !enabled,
                        "legacy and malformed settings");
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".bak");
            }
            var shot = new Shot(image, new R(-1250, 0, 1250, 800), 1.25, true, day);
            shot.PrepareKeyboardWindow(new R(-1350, 125, 600, 250));
            Require(shot.SelectKeyboardWindow() && shot.box == new Rect(0, 100, 400, 200) &&
                        !shot.SelectKeyboardWindow(),
                    "space picks clipped active window");
            int copies = 0;
            shot.writeImage = b =>
            {
                if (b.PixelWidth == 500 && b.PixelHeight == 250)
                    copies++;
            };
            shot.Copy();
            Require(copies == 1, "keyboard copy");
            Require(CurrentDisplay(IntPtr.Zero).IsEmpty && !SameForeground(IntPtr.Zero, IntPtr.Zero) &&
                        !SameForeground(new IntPtr(20), new IntPtr(21)),
                    "reject missing or changed foreground");
            var prefs = behavior;
            try
            {
                ActivateOptions(Standard | Option.Recent);
                Require(!DirectCopy(image, x =>
                                           { throw new IOException(); }) &&
                            Recent.Items.Count == 0,
                        "direct failure keeps history clean");
                Require(DirectCopy(image,
                                   x =>
                                   {
                                       if (x == image)
                                           copies++;
                                   }) &&
                            copies == 2 && Recent.Items.Count == 1,
                        "direct copy once");
            }
            finally
            {
                Recent.Clear();
                behavior = prefs;
            }
            if (day && SystemTests)
            {
                // Register on this test thread only. Do not send keys to the desktop.
                const uint mods = 0x4007;
                bool claimed = false;
                for (uint vk = 0x87; vk >= 0x80; vk--)
                {
                    if (!RegisterHotKey(IntPtr.Zero, 220, mods, vk))
                        continue;
                    try
                    {
                        bool duplicate = RegisterHotKey(IntPtr.Zero, 221, mods, vk);
                        if (duplicate)
                            UnregisterHotKey(IntPtr.Zero, 221);
                        Require(!duplicate, "native collision");
                        claimed = true;
                    }
                    finally
                    {
                        Require(UnregisterHotKey(IntPtr.Zero, 220), "native release");
                    }
                    break;
                }
                Require(claimed, "native registration");
            }
        }
        static void CheckUI()
        {
            var data = new byte[1250 * 800 * 4];
            var src = BitmapSource.Create(1250, 800, 96, 96, PixelFormats.Bgr32, null, data, 5000);
            foreach (bool day in new[] { true, false })
            {
                var main = new Mist { quick = false };
                main.shortcut.Id = 91;
                int launched = -1;
                bool full = false;
                var theme = new Skin(day, true);
                CheckShortcuts(theme, day, src);
                CheckBehavior(theme, day, src);
                CheckPrivacy(theme, day);
                bool fastMode = false, autoStart = false, quit = false, opened = false,
                     openedSettings = false;
                var menu = main.MenuBody(theme, new R(0, 0, 2560, 1440), false,
                                         (sec, all) =>
                                         {
                                             launched = sec;
                                             full = all;
                                         },
                                         () =>
                                         { quit = true; },
                                         v => fastMode = v, v => autoStart = v, () => opened = true,
                                         () => openedSettings = true);
                var rows = (StackPanel)menu.Child;
                Press((Button)rows.Children[0]);
                Require(launched == 0 && !full, "region");
                Press((Button)rows.Children[1]);
                Require(full, "screen");
                var times = (StackPanel)((Grid)rows.Children[2]).Children[1];
                for (int step = 0; step < 3; step++)
                {
                    Press((Button)times.Children[step * 2]);
                    Require(launched == new[] { 3, 5, 10 }[step] && !full, "delay");
                }
                Press((Button)rows.Children[4]);
                Require(fastMode && !autoStart, "copy toggle");
                Press((Button)rows.Children[5]);
                Require(fastMode && autoStart, "login toggle");
                Press((Button)rows.Children[4]);
                Press((Button)rows.Children[5]);
                Require(!fastMode && !autoStart, "switches off");
                var pairMenu = (StackPanel)rows.Children[6];
                Press((Button)pairMenu.Children[0]);
                Press((Button)pairMenu.Children[3]);
                Require(opened && openedSettings, "open appearance");
                Press((Button)rows.Children[8]);
                Require(quit, "quit");
                var isolated = main.MenuBody(theme, new R(0, 0, 2560, 1440), false,
                                             (sec, all) =>
                                             {},
                                             () =>
                                             {},
                                             v =>
                                             {},
                                             v =>
                                             {});
                var isolatedRows = (StackPanel)isolated.Child;
                var sheet =
                    new Canvas { Background = day ? B("#F0F1F3") : B("#17181B"), Width = 246, Height = 288 };
                Put(sheet, isolated, 20, 18);
                var variant = day ? "Light" : "Dark";
                Render(sheet, 246, 288, "Menu" + variant);
                Require(isolated.ActualWidth <= 208 && isolated.ActualHeight <= 250, "menu dimensions");
                var first = (Button)isolatedRows.Children[0];
                var line = (Grid)((Border)((Grid)first.Content).Children[0]).Child;
                Require(line.ActualWidth - line.Children[0].DesiredSize.Width -
                                line.Children[1].DesiredSize.Width >
                            8,
                        "menu spacing");
                theme.Pointer(first, true, false, false);
                Render(sheet, 246, 288, "MenuHover" + variant);
                theme.Pointer(first, false, false, false);
                CheckLook(theme, day, variant);
                var w = new Shot(src, new R(0, 0, 1250, 800), 1.25, false, day);
                w.box = new Rect(100, 120, 780, 280);
                w.Draw();
                Require(!w.undo.IsEnabled && !w.redo.IsEnabled, "initial history");
                Press(w.choices[7]);
                w.a = new Point(150, 190);
                w.Number();
                Require(w.ink.Children.Count == 1 && w.undo.IsEnabled, "step");
                Press(w.undo);
                Require(w.redo.IsEnabled && w.ink.Children.Count == 0, "undo");
                Press(w.redo);
                Require(w.ink.Children.Count == 1, "redo");
                foreach (int n in w.order)
                {
                    Press(w.choices[n]);
                    Require(w.mode == n && (n == 0) == (w.options == null), "tool " + n);
                }
                Press(w.choices[2]);
                var opts = (StackPanel)w.options.Child;
                Press((Button)opts.Children[8]);
                Require(w.ci == 4, "color");
                Press((Button)((StackPanel)w.options.Child).Children[15]);
                Require(w.sizes[2] == 2, "width");
                w.sizes[2] = 1;
                w.ci = 0;
                w.color = B(w.palette[0]);
                w.Select(2);
                w.Draw();
                foreach (var box in new[] { new Rect(5, 5, 200, 170), new Rect(610, 400, 385, 230),
                                            new Rect(0, 0, 1000, 640) })
                {
                    w.box = box;
                    w.Draw();
                    Require(Canvas.GetLeft(w.bar) >= 0 && Canvas.GetLeft(w.bar) + w.bw <= w.Width + 1 &&
                                Canvas.GetTop(w.bar) + w.bh <= w.Height + 1,
                            "clamp");
                    Require(Canvas.GetTop(w.options) >= 0 &&
                                Canvas.GetTop(w.options) + w.options.DesiredSize.Height <= w.Height + 1,
                            "options");
                }
                w.custom = new Point(202, 135);
                w.Locate();
                Require(Math.Abs(Canvas.GetTop(w.bar) - 135) < .1, "drag");
                Require(DispatchToButton(w.undo, Key.Enter) && DispatchToButton(w.redo, Key.Space) &&
                            !DispatchToButton(w, Key.Enter),
                        "button focus");
                main.Delay(5);
                Require(main.active && main.countdown != null, "delay started");
                Require(!TryClipboard(src, b =>
                                           { throw new IOException("clipboard busy"); }),
                        "local pin failure");
                Require(main.active && main.countdown != null, "delay preserved");
                main.ClearCountdown();
                Require(!main.active && main.Content == main.orb, "delay canceled");
                var pair = new Shot(src, new R(0, 0, 1250, 800), 1.25, false, day);
                pair.box = new Rect(40, 40, 600, 300);
                pair.Draw();
                bool closed = false;
                int copied = 0;
                pair.Closed += delegate
                {
                    closed = true;
                };
                pair.Change(7);
                pair.a = new Point(120, 120);
                pair.Number();
                pair.writeImage = b =>
                { throw new IOException("busy"); };
                Press(pair.duplicateButton);
                Require(!closed && pair.status.Text.Contains("失败") && pair.ink.Children.Count == 1,
                        "clipboard failure keeps editor");
                pair.writeImage = b =>
                {
                    if (b.PixelWidth == 750 && b.PixelHeight == 375)
                        copied++;
                };
                Press(pair.duplicateButton);
                Require(closed && copied == 1, "copy writes once and closes");
                var finish = new Shot(src, new R(0, 0, 1250, 800), 1.25, false, day);
                finish.box = new Rect(40, 40, 600, 300);
                finish.Draw();
                closed = false;
                finish.Closed += delegate
                {
                    closed = true;
                };
                finish.writeImage = b =>
                { copied++; };
                Press(finish.doneButton);
                Require(closed && copied == 1, "check closes without writing");
                Require(AutomationProperties.GetName(pair.duplicateButton) == "完成并复制" &&
                            AutomationProperties.GetName(finish.doneButton) == "仅完成",
                        "tooltips");
                var sample = new Shot(src, new R(0, 0, 1250, 800), 1.25, false, day);
                sample.root.Width = 720;
                sample.root.Height = 252;
                sample.paper.Children.RemoveAt(0);
                sample.paper.Background = Glaze(.36, "#F8F8F8", "#DADADA", "#777777", "#262626", "#151515");
                sample.box = new Rect(48, 54, 624, 112);
                sample.Draw();
                Render(sample.root, 720, 252, day ? "SelectionLight" : "SelectionDark");
                foreach (UIElement item in sample.tools.Children)
                {
                    var button = item as Button;
                    if (button == null)
                        continue;
                    var layer = (Grid)button.Content;
                    Require(((SolidColorBrush)((Border)layer.Children[0]).Background).Color.A == 0,
                            "no fixed button fill");
                    var fill = (SolidColorBrush)((Border)layer.Children[1]).Background;
                    Require(fill.Color.A == 0, "idle transparent");
                    sample.t.Pointer(button, true, false, false);
                    Require((fill.Color.A > 0) == button.IsEnabled, "hover only when enabled");
                    sample.t.Pointer(button, false, false, false);
                    Require(fill.Color.A == 0, "leave clears");
                }
                sample.t.Pointer(sample.duplicateButton, true, false, false);
                Render(sample.root, 720, 252, day ? "HoverLight" : "HoverDark");
                sample.t.Pointer(sample.duplicateButton, false, false, false);
                w.root.Children.Remove(w.bar);
                w.root.Children.Remove(w.options);
                var plate = new Canvas { Width = 976, Height = 382,
                                         Background = day ? Glaze(.75, "#E8EFF6", "#D2E1F2", "#B1C5E3")
                                                          : Glaze(.75, "#1B2636", "#233752", "#344B6A") };
                Put(plate, menu, 67, 67);
                Put(plate, w.bar, 340, 154);
                Put(plate, w.options, 384, 214);
                var file = day ? "Light" : "Dark";
                Render(plate, 976, 382, file);
                // The preview is deliberately unattached. Hit-test its rendered visual tree.
                foreach (Button button in new List<Button>(w.choices) { w.duplicateButton, w.doneButton })
                {
                    var pt = button.TranslatePoint(new Point(16, 16), plate);
                    var hit = VisualTreeHelper.HitTest(plate, pt);
                    Require(button.ActualWidth >= 32 && hit != null &&
                                (button.IsAncestorOf(hit.VisualHit) || hit.VisualHit == button),
                            "geometry " + pt);
                }
                Require(w.bar.ActualWidth < 640 && menu.ActualHeight <= 350, "preview overflow");
            }
        }
    }
}
