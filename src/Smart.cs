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
    static partial class Reader
    {
        static Type TypeOf(string name)
        {
            return Type.GetType(name + ", " + name.Substring(0, name.LastIndexOf('.')) +
                                    ", ContentType=WindowsRuntime",
                                true);
        }
        static object Wait(object operation, Type result)
        {
            foreach (var fn in typeof(System.WindowsRuntimeSystemExtensions).GetMethods())
            {
                if (fn.Name != "AsTask" || !fn.IsGenericMethodDefinition ||
                    fn.GetGenericArguments().Length != 1 || fn.GetParameters().Length != 1)
                    continue;
                if (fn.GetParameters()[0].ParameterType.Name != "IAsyncOperation`1")
                    continue;
                var task = (System.Threading.Tasks.Task)fn.MakeGenericMethod(result).Invoke(
                    null, new object[] { operation });
                task.GetAwaiter().GetResult();
                return task.GetType().GetProperty("Result").GetValue(task, null);
            }
            throw new NotSupportedException();
        }
        public static string Read(byte[] pixels, int w, int h, List<Rect> hits = null)
        {
            var engine = TypeOf("Windows.Media.Ocr.OcrEngine");
            var language = TypeOf("Windows.Globalization.Language");
            var zh = Activator.CreateInstance(language, "zh-Hans-CN");
            var ocr = engine.GetMethod("TryCreateFromLanguage").Invoke(null, new[] { zh }) ??
                      engine.GetMethod("TryCreateFromUserProfileLanguages").Invoke(null, null);
            if (ocr == null)
                throw new NotSupportedException();
            var bitmap = TypeOf("Windows.Graphics.Imaging.SoftwareBitmap");
            var format = Enum.Parse(TypeOf("Windows.Graphics.Imaging.BitmapPixelFormat"), "Bgra8");
            var alpha = Enum.Parse(TypeOf("Windows.Graphics.Imaging.BitmapAlphaMode"), "Ignore");
            var ext =
                typeof(System.WindowsRuntimeSystemExtensions)
                    .Assembly.GetType(
                        "System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions", true);
            object buffer =
                ext.GetMethod("AsBuffer", new[] { typeof(byte[]) }).Invoke(null, new object[] { pixels });
            object image = null;
            foreach (var fn in bitmap.GetMethods())
                if (fn.Name == "CreateCopyFromBuffer" && fn.GetParameters().Length == 5)
                    image = fn.Invoke(null, new object[] { buffer, format, w, h, alpha });
            if (image == null)
                throw new NotSupportedException();
            using ((IDisposable)image)
            {
                var type = TypeOf("Windows.Media.Ocr.OcrResult");
                var result = Wait(engine.GetMethod("RecognizeAsync").Invoke(ocr, new[] { image }), type);
                var lines = (System.Collections.IEnumerable)type.GetProperty("Lines").GetValue(result, null);
                var text = new System.Text.StringBuilder();
                var lineType = TypeOf("Windows.Media.Ocr.OcrLine");
                foreach (var line in lines)
                {
                    if (hits != null)
                    {
                        FindMatches(lineType, line, hits);
                        continue;
                    }
                    string value = (string)lineType.GetProperty("Text").GetValue(line, null);
                    text.AppendLine(System.Text.RegularExpressions.Regex.Replace(
                        value, @"(?<=[\u3400-\u9fff]) +(?=[\u3400-\u9fff])", ""));
                }
                return text.ToString().Trim();
            }
        }
    }
    partial class Shot
    {
        List<R> windows;
        Rect pending;
        bool busy;
        bool passedThreshold;
        void TraceSelection(Point point)
        {
            box = new Rect(a, point);
            if ((point - a).Length >= 2.5)
                passedThreshold = true;
        }
        void ResolveClick()
        {
            if (passedThreshold || windows == null || (box.Width * k >= 2 && box.Height * k >= 2))
                return;
            var picked = Pick(a);
            if (picked.Width > 0)
                box = picked;
        }
        public void TryPrepare(Func<R, List<R>> enumerate)
        {
            try
            {
                PrepareWindows(enumerate);
            }
            catch (Exception ex)
            {
                if (enumerate == WindowsOn)
                    Error(ex);
                windows = null;
                pending = new Rect();
                Draw();
            }
        }
        void PrepareWindows(Func<R, List<R>> enumerate)
        {
            if (!Uses(Option.Window))
                return;
            windows = enumerate(screenArea);
            var p = F.Cursor.Position;
            HoverWindow(new Point((p.X - screenArea.X) / k, (p.Y - screenArea.Y) / k));
        }
        Rect Pick(Point p)
        {
            if (windows == null)
                return new Rect();
            int x = screenArea.Left + (int)(p.X * k), y = screenArea.Top + (int)(p.Y * k);
            foreach (var w in windows)
                if (w.Contains(x, y))
                    return new Rect((w.Left - screenArea.Left) / k, (w.Top - screenArea.Top) / k, w.Width / k,
                                    w.Height / k);
            return new Rect();
        }
        void HoverWindow(Point p)
        {
            if (box.Width > 0 || windows == null || op != 0)
                return;
            var r = Pick(p);
            if (pending == r)
                return;
            pending = r;
            Draw();
        }
        void ShowWindowHint()
        {
            var r = pending;
            double edge = 1 / k;
            Put(ui,
                new Rectangle { Width = r.Width, Height = r.Height, Stroke = B("#BF101011"),
                                StrokeThickness = 3 * edge },
                r.Left, r.Top);
            Put(ui,
                new Rectangle { Width = r.Width, Height = r.Height, Stroke = Brushes.White,
                                StrokeThickness = edge },
                r.Left, r.Top);
            var p = Pixels(r);
            status.Text = p.Width + " × " + p.Height +
                          (quick ? "    单击复制   ·   Shift 标注" : "    单击选窗   ·   拖动框选") +
                          WindowKeyHint + "   ·   Ctrl + A 全屏";
            tag.Measure(new Size(double.PositiveInfinity, 80));
            double x = Clamp(r.Left + 8, 6, Width - tag.DesiredSize.Width - 6);
            double y = r.Top >= 40 ? r.Top - tag.DesiredSize.Height - 8 : r.Top + 10;
            Put(ui, tag, x, Clamp(y, 6, Height - tag.DesiredSize.Height - 6));
        }
        void Nudge(int dx, int dy, bool resize)
        {
            var p = Pixels(box);
            if (resize)
            {
                p.Width = (int)Clamp(p.Width + dx, 2, src.PixelWidth - p.X);
                p.Height = (int)Clamp(p.Height + dy, 2, src.PixelHeight - p.Y);
            }
            else
            {
                p.X = (int)Clamp(p.X + dx, 0, src.PixelWidth - p.Width);
                p.Y = (int)Clamp(p.Y + dy, 0, src.PixelHeight - p.Height);
            }
            box = new Rect(p.X / k, p.Y / k, p.Width / k, p.Height / k);
            Draw();
        }
        static byte[] OcrPixels(BitmapSource image, out int w, out int h)
        {
            double factor = Math.Min(1, 3800.0 / Math.Max(image.PixelWidth, image.PixelHeight));
            if (factor < 1)
                image = new TransformedBitmap(image, new ScaleTransform(factor, factor));
            var raw = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            w = raw.PixelWidth;
            h = raw.PixelHeight;
            byte[] data = new byte[checked(w * h * 4)];
            raw.CopyPixels(data, w * 4, 0);
            return data;
        }
        async void ReadSelection()
        {
            if (busy || box.Width == 0)
                return;
            Commit();
            busy = true;
            Focus();
            bar.IsEnabled = false;
            if (options != null)
                options.IsEnabled = false;
            Failure("正在本机识别文字    ·    Esc 取消");
            try
            {
                int width, height;
                var data = OcrPixels(Result(), out width, out height);
                var value = await System.Threading.Tasks.Task.Run(() => Reader.Read(data, width, height));
                if (!IsVisible)
                    return;
                if (String.IsNullOrWhiteSpace(value))
                {
                    Failure("未识别到文字，请调整范围");
                    return;
                }
                try
                {
                    var textData = new F.DataObject();
                    textData.SetText(value, F.TextDataFormat.UnicodeText);
                    F.Clipboard.SetDataObject(textData, true, 8, 45);
                }
                catch (Exception)
                {
                    Failure("文字复制失败，请重试");
                    return;
                }
                Close();
            }
            catch (Exception ex)
            {
                if (IsVisible)
                {
                    Error(ex);
                    Failure("文字识别不可用，请检查 Windows 语言包");
                }
            }
            finally
            {
                busy = false;
                bar.IsEnabled = true;
                if (options != null)
                    options.IsEnabled = true;
            }
        }
    }
}
