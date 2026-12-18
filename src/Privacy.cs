using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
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

    static partial class Reader
    {
        // Work in normalized OCR word runs. Keep one bounding box per character
        // so numbers split into several words still make a single suggestion.
        static readonly Regex sensitive = new Regex(
            @"[a-zA-Z0-9._%+\-]{1,64}@[a-zA-Z0-9.\-]{1,253}\.[a-zA-Z]{2,24}|(?<![0-9])(?:(?:\+?86-?)?1[3-9]" +
            @"[0-9]-?[0-9]{4}-?[0-9]{4}|[0-9]{17}[Xx]|[0-9](?:-?[0-9]){15,18})(?![0-9])",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));
        static double Axis(object rect, string name)
        {
            var prop = rect.GetType().GetProperty(name);
            return Convert.ToDouble(prop != null ? prop.GetValue(rect, null)
                                                 : rect.GetType().GetField(name).GetValue(rect));
        }
        static void FindMatches(Type lineType, object line, List<Rect> hits)
        {
            var words = (System.Collections.IEnumerable)lineType.GetProperty("Words").GetValue(line, null);
            var type = TypeOf("Windows.Media.Ocr.OcrWord");
            var text = new StringBuilder();
            var bounds = new List<Rect>();
            foreach (var word in words)
            {
                var raw = type.GetProperty("BoundingRect").GetValue(word, null);
                var r = new Rect(Axis(raw, "X"), Axis(raw, "Y"), Axis(raw, "Width"), Axis(raw, "Height"));
                string value = (string)type.GetProperty("Text").GetValue(word, null);
                if (bounds.Count > 0 && r.Left - bounds[bounds.Count - 1].Right > Math.Max(5, r.Height * .9))
                {
                    text.Append(' ');
                    bounds.Add(Rect.Empty);
                }
                foreach (char ch in value.Normalize(NormalizationForm.FormKC))
                {
                    if (Char.IsWhiteSpace(ch))
                        continue;
                    text.Append(ch);
                    bounds.Add(r);
                }
            }
            MatchRun(text.ToString(), bounds, hits);
        }
        public static void MatchRun(string text, List<Rect> positions, List<Rect> hits)
        {
            foreach (Match match in sensitive.Matches(text))
            {
                Rect r = Rect.Empty;
                for (int i = match.Index; i < match.Index + match.Length; i++)
                    r.Union(positions[i]);
                if (!r.IsEmpty && r.Width > 0 && r.Height > 0 && !hits.Contains(r))
                    hits.Add(r);
            }
        }
    }
    partial class Shot
    {
        sealed class MaskLayer : Canvas
        {
            public readonly List<Int32Rect> Areas = new List<Int32Rect>();
        }
        sealed class Suggestion
        {
            public Int32Rect Pixels;
            public Border Frame;
            public bool Selected = true;
        }
        Canvas review;
        List<Suggestion> suggestions;
        TextBlock reviewCount;
        Button applyMasks;
        static readonly Brush cover = B("#17181B");
        // Repaint the masks at exact source-pixel boundaries, including after
        // a selection resize or a later mosaic over an existing mask.
        void ExportMasks(DrawingContext g, Int32Rect crop)
        {
            foreach (UIElement element in ink.Children)
            {
                var layer = element as MaskLayer;
                if (layer == null)
                    continue;
                foreach (var r in layer.Areas)
                    g.DrawRectangle(cover, null, new Rect(r.X - crop.X, r.Y - crop.Y, r.Width, r.Height));
            }
        }
        async void ScanPrivacy()
        {
            if (busy || op != 0 || moving || box.Width <= 0 || box.Height <= 0)
                return;
            Commit();
            Focus();
            SetScanning(true);
            try
            {
                Failure("正在本机查找敏感信息    ·    Esc 退出");
                int w = 1, h = 1;
                var hits = new List<Rect>();
                bool failed = false;
                try
                {
                    var data = OcrPixels(Result(), out w, out h);
                    await System.Threading.Tasks.Task.Run(() => Reader.Read(data, w, h, hits));
                }
                catch (Exception)
                {
                    hits.Clear();
                    failed = true;
                }
                if (!IsVisible)
                    return;
                BeginReview(hits, w, h, failed);
            }
            catch (Exception)
            {
                if (IsVisible)
                {
                    if (review != null)
                        EndReview(false);
                    Failure("智能打码不可用，请手动打码");
                }
            }
            finally
            {
                if (review == null)
                    SetScanning(false);
            }
        }
        void SetScanning(bool active)
        {
            busy = active;
            bar.IsEnabled = !active;
            if (options != null)
                options.IsEnabled = !active;
        }
        static Int32Rect MaskBounds(Rect r, Int32Rect p, int w, int h)
        {
            double pad = Math.Max(3, r.Height * .20);
            int left = (int)Clamp(Math.Floor((r.Left - pad) * p.Width / w), 0, p.Width);
            int top = (int)Clamp(Math.Floor((r.Top - pad) * p.Height / h), 0, p.Height);
            int right = (int)Clamp(Math.Ceiling((r.Right + pad) * p.Width / w), left, p.Width);
            int bottom = (int)Clamp(Math.Ceiling((r.Bottom + pad) * p.Height / h), top, p.Height);
            return new Int32Rect(p.X + left, p.Y + top, right - left, bottom - top);
        }
        Border draft;
        Point dragOrigin;
        Suggestion pressedMask;
        bool movedMask;
        void AddSuggestion(Int32Rect r)
        {
            if (r.Width < 1 || r.Height < 1)
                return;
            var item = new Suggestion { Pixels = r };
            var frame =
                new Border { Width = r.Width / k, Height = r.Height / k, BorderThickness = new Thickness(1.4),
                             CornerRadius = new CornerRadius(3), Cursor = Cursors.Hand };
            var inner = new Border { BorderBrush = B("#AEFFFFFF"), BorderThickness = new Thickness(.75),
                                     CornerRadius = new CornerRadius(2) };
            if (frame.Width >= 24 && frame.Height >= 15)
            {
                var badge = Tile(Icon("check", Brushes.White, 10), cover, 7);
                badge.Width = badge.Height = 14;
                badge.HorizontalAlignment = HorizontalAlignment.Right;
                badge.VerticalAlignment = VerticalAlignment.Top;
                badge.Margin = new Thickness(0, -7, -7, 0);
                badge.BorderBrush = Brushes.White;
                badge.BorderThickness = new Thickness(1);
                inner.Child = badge;
            }
            frame.Child = inner;
            item.Frame = frame;
            suggestions.Add(item);
            frame.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                BeginDraft(e.GetPosition(review), item);
            };
            Put(review, frame, r.X / k, r.Y / k);
        }
        void BeginDraft(Point pt, Suggestion hit)
        {
            if (draft != null || !review.CaptureMouse())
                return;
            StartDraft(pt, hit);
        }
        void StartDraft(Point pt, Suggestion hit)
        {
            dragOrigin = pt;
            pressedMask = hit;
            movedMask = false;
            draft = new Border { Width = 0,
                                 Height = 0,
                                 Background = B("#8C31333B"),
                                 BorderBrush = Brushes.White,
                                 BorderThickness = new Thickness(1),
                                 IsHitTestVisible = false };
            Put(review, draft, pt.X, pt.Y);
        }
        void TrackDraft(Point pt)
        {
            if ((pt - dragOrigin).Length >= 3)
                movedMask = true;
            if (pressedMask != null && !movedMask)
                return;
            var r = DraftArea(pt);
            Put(review, draft, r.X, r.Y);
            draft.Width = r.Width;
            draft.Height = r.Height;
        }
        void FinishDraft(Point pt)
        {
            TrackDraft(pt);
            var r = DraftArea(pt);
            var hit = pressedMask;
            bool click = hit != null && !movedMask;
            DropDraft();
            if (click)
                ToggleMask(hit);
            else
                AddManual(r);
        }
        void DrawManually()
        {
            review.MouseLeftButtonDown += (s, e) =>
            {
                var pt = e.GetPosition(review);
                if (e.OriginalSource != review || !box.Contains(pt))
                    return;
                e.Handled = true;
                BeginDraft(pt, null);
            };
            review.MouseMove += (s, e) =>
            {
                if (draft != null)
                    TrackDraft(e.GetPosition(review));
            };
            review.MouseLeftButtonUp += (s, e) =>
            {
                if (draft == null)
                    return;
                e.Handled = true;
                FinishDraft(e.GetPosition(review));
            };
            review.LostMouseCapture += (s, e) =>
            {
                if (draft != null && !review.IsMouseCaptured)
                    DropDraft();
            };
        }
        Rect DraftArea(Point point)
        {
            return new Rect(dragOrigin, new Point(Clamp(point.X, box.Left, box.Right),
                                                  Clamp(point.Y, box.Top, box.Bottom)));
        }
        void DropDraft()
        {
            review.Children.Remove(draft);
            draft = null;
            pressedMask = null;
            movedMask = false;
            if (review.IsMouseCaptured)
                review.ReleaseMouseCapture();
        }
        void AddManual(Rect r)
        {
            r.Intersect(box);
            if (r.IsEmpty || r.Width * k < 2 || r.Height * k < 2)
                return;
            var p = Pixels(box);
            int x = Math.Max(p.X, (int)Math.Floor(r.Left * k)), y = Math.Max(p.Y, (int)Math.Floor(r.Top * k));
            int right = Math.Min(p.X + p.Width, (int)Math.Ceiling(r.Right * k)),
                bottom = Math.Min(p.Y + p.Height, (int)Math.Ceiling(r.Bottom * k));
            AddSuggestion(new Int32Rect(x, y, right - x, bottom - y));
            UpdateReview();
        }
        void BeginReview(List<Rect> hits, int w, int h, bool failed = false)
        {
            // Only this shot leaves quick-copy mode. A fresh selection clears ink.
            quick = false;
            SetScanning(true);
            ui.Children.Remove(tag);
            bar.Visibility = Visibility.Hidden;
            if (options != null)
                options.Visibility = Visibility.Hidden;
            review = new Canvas { Width = Width, Height = Height, Background = Brushes.Transparent,
                                  Cursor = Cursors.Cross };
            Put(root, review, 0, 0);
            var p = Pixels(box);
            suggestions = new List<Suggestion>();
            foreach (Rect hit in hits)
                AddSuggestion(MaskBounds(hit, p, w, h));
            DrawManually();
            reviewCount = Label("", t.text, 12, true);
            reviewCount.MinWidth = 67;
            applyMasks = t.Btn(Row(Icon("check", t.text, 16), Gap(4), Label("应用", t.text, 12)),
                               () => EndReview(true), "应用已选遮挡", "Enter", 62, 30, null, 8);
            var cancel =
                t.Btn(Label("取消", t.muted, 12), () => EndReview(false), "返回编辑", "Esc", 46, 30, null, 8);
            string prompt = failed                   ? "识别不可用 · 请手动框选"
                            : suggestions.Count == 0 ? "未匹配 · 可手动框选"
                                                     : "点击切换 · 拖框补充";
            var row = Row(Gap(7), Icon("mask", t.text, 16), Gap(6), reviewCount, Gap(9),
                          Label(prompt, t.muted, 11), Gap(7), t.Rule(true), cancel, applyMasks);
            UpdateReview();
            var strip = t.Panel(row, 13, 5);
            strip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var area = MonitorAt(new Point(box.Right - 1, box.Bottom - 1));
            double width = strip.DesiredSize.Width, height = strip.DesiredSize.Height;
            if (width > area.Width - 12 && area.Width > 12)
            {
                double scale = (area.Width - 12) / width;
                strip.LayoutTransform = new ScaleTransform(scale, scale);
                width *= scale;
                height *= scale;
            }
            var start = new Point(Clamp(box.Right - width, area.Left + 6, area.Right - width - 6),
                                  Clamp(box.Bottom + 10, area.Top + 6, area.Bottom - height - 6));
            var best = start;
            int overlaps = Int32.MaxValue;
            foreach (double y in new[] { start.Y, box.Top - height - 10, area.Bottom - height - 8,
                                         area.Top + 8 })
                foreach (double x in new[] { start.X, area.Left + 8, area.Right - width - 8 })
                {
                    var candidate = new Rect(x, y, width, height);
                    if (!area.Contains(candidate))
                        continue;
                    int count = suggestions
                                    .FindAll(s => candidate.IntersectsWith(
                                                 new Rect(s.Pixels.X / k, s.Pixels.Y / k, s.Pixels.Width / k,
                                                          s.Pixels.Height / k)))
                                    .Count;
                    if (count < overlaps)
                    {
                        overlaps = count;
                        best = candidate.TopLeft;
                    }
                }
            Panel.SetZIndex(strip, 10);
            Put(review, strip, best.X, best.Y);
            // Allow the strip to be moved when a dense full-screen image has no free edge.
            Point down = new Point();
            row.Cursor = Cursors.SizeAll;
            row.MouseLeftButtonDown += (s, e) =>
            {
                if (e.Handled)
                    return;
                down = e.GetPosition(strip);
                row.CaptureMouse();
                e.Handled = true;
            };
            row.MouseMove += (s, e) =>
            {
                if (!row.IsMouseCaptured)
                    return;
                var q = e.GetPosition(review);
                Put(review, strip, Clamp(q.X - down.X, 0, Width - width),
                    Clamp(q.Y - down.Y, 0, Height - height));
            };
            row.MouseLeftButtonUp += (s, e) =>
            {
                if (row.IsMouseCaptured)
                    row.ReleaseMouseCapture();
            };
            Focus();
        }
        void ToggleMask(Suggestion item)
        {
            item.Selected = !item.Selected;
            UpdateReview();
        }
        void UpdateReview()
        {
            int n = 0;
            foreach (var s in suggestions)
            {
                if (s.Selected)
                    n++;
                s.Frame.BorderBrush = s.Selected ? B("#EE23252A") : B("#909398A2");
                s.Frame.Background = s.Selected ? B("#7331333B") : Brushes.Transparent;
                ((Border)s.Frame.Child).Visibility = s.Selected ? Visibility.Visible : Visibility.Hidden;
            }
            reviewCount.Text = "已选 " + n + " / " + suggestions.Count;
            applyMasks.IsEnabled = n > 0;
            applyMasks.Opacity = n > 0 ? 1 : .45;
        }
        void EndReview(bool apply)
        {
            if (review == null)
                return;
            if (draft != null)
            {
                DropDraft();
                return;
            }
            if (apply)
            {
                var layer = new MaskLayer { Width = Width, Height = Height, IsHitTestVisible = false };
                foreach (var item in suggestions)
                    if (item.Selected)
                    {
                        var r = item.Pixels;
                        layer.Areas.Add(r);
                        Put(layer, new Rectangle { Width = r.Width / k, Height = r.Height / k, Fill = cover },
                            r.X / k, r.Y / k);
                    }
                if (layer.Areas.Count == 0)
                    return;
                Panel.SetZIndex(layer, 1000);
                ink.Children.Add(layer);
                history.Clear();
            }
            root.Children.Remove(review);
            review = null;
            suggestions = null;
            applyMasks = null;
            reviewCount = null;
            SetScanning(false);
            Draw();
            Focus();
        }
    }
}
