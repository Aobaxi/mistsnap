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

    static class DragExport
    {
        // Native file-drop consumers need a real file until they finish importing.
#if TESTS
        static readonly string Folder = IO.Combine(home, "drag-test");
#else
        static readonly string Folder = IO.Combine(IO.GetTempPath(), "MistSnap", "Drag");
#endif
        static readonly Dictionary<string, DateTime> pending = new Dictionary<string, DateTime>();
        static readonly DispatcherTimer cleanup = CreateTimer();
        static DispatcherTimer CreateTimer()
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            timer.Tick += delegate
            {
                Purge(DateTime.UtcNow);
            };
            return timer;
        }
        static bool SafeDirectory()
        {
            foreach (var dir in new[] { IO.GetDirectoryName(Folder), Folder })
                if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    return false;
            return true;
        }
        static bool Owned(string path)
        {
            Guid id;
            return IO.GetDirectoryName(path) == Folder && IO.GetExtension(path) == ".png" &&
                   Guid.TryParseExact(IO.GetFileNameWithoutExtension(path), "N", out id);
        }
        static void Remove(string path)
        {
            try
            {
                if (!Owned(path) || !SafeDirectory())
                    return;
                File.Delete(path);
                pending.Remove(path);
                return;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            pending[path] = DateTime.UtcNow;
            cleanup.Start();
        }
        static void Purge(DateTime now)
        {
            foreach (var file in new List<string>(pending.Keys))
                if (pending[file] <= now)
                    Remove(file);
            if (pending.Count == 0)
                cleanup.Stop();
        }
        public static void Clean()
        {
            Purge(DateTime.MaxValue);
        }
        public static void Sweep()
        {
            try
            {
                if (!Directory.Exists(Folder) || !SafeDirectory())
                    return;
                var now = DateTime.UtcNow;
                foreach (string path in Directory.EnumerateFiles(Folder, "*.png"))
                {
                    if (!Owned(path))
                        continue;
                    var created = File.GetLastWriteTimeUtc(path);
                    pending[path] = (created > now ? now : created).AddMinutes(10);
                }
                Purge(now);
                if (pending.Count > 0)
                    cleanup.Start();
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        public static bool Send(DependencyObject origin, BitmapSource bitmap)
        {
            return Transfer(bitmap, d => DragDrop.DoDragDrop(origin, d, DragDropEffects.Copy));
        }
        public static bool Transfer(BitmapSource bitmap, Func<DataObject, DragDropEffects> drop)
        {
            if (!SafeDirectory())
                throw new IOException();
            Directory.CreateDirectory(Folder);
            var path = IO.Combine(Folder, Guid.NewGuid().ToString("N") + ".png");
            bool keep = false;
            try
            {
                using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    png.Save(f);
                }
                var data = new DataObject();
                data.SetData(DataFormats.FileDrop, new[] { path });
                data.SetImage(bitmap);
                if ((drop(data) & DragDropEffects.Copy) == 0)
                    return false;
                pending[path] = DateTime.UtcNow.AddMinutes(10);
                cleanup.Start();
                keep = true;
                return true;
            }
            finally
            {
                if (!keep)
                    Remove(path);
            }
        }
    }
    partial class Shot
    {
        void HookExportDrag()
        {
            var button = duplicateButton;
            Point? down = null;
            var label = Label("点击复制  ·  拖出 PNG", Brushes.White, 12);
            button.ToolTip =
                new ToolTip { Content = Tile(label, B("#F521252D"), 8, 10, 6),
                              BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                              Padding = new Thickness(0), HasDropShadow = false };
            button.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!busy)
                    down = e.GetPosition(root);
            };
            button.LostMouseCapture += delegate
            {
                down = null;
            };
            button.PreviewMouseLeftButtonUp += delegate
            {
                down = null;
            };
            button.PreviewMouseMove += (s, e) =>
            {
                if (busy || down == null || e.LeftButton != MouseButtonState.Pressed)
                    return;
                var delta = e.GetPosition(root) - down.Value;
                if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;
                e.Handled = true;
                down = null;
                button.ReleaseMouseCapture();
                busy = true;
                bool sent = false, problem = false;
                try
                {
                    Commit();
                    var output = new WriteableBitmap(Result());
                    output.Freeze();
                    Hide();
                    DwmFlush();
                    sent = DragExport.Send(this, output);
                    if (sent)
                        Recent.Add(output);
                }
                catch (Exception)
                {
                    problem = true;
                }
                finally
                {
                    busy = false;
                }
                if (sent)
                {
                    Close();
                    return;
                }
                if (!IsVisible)
                {
                    Show();
                    Activate();
                    Focus();
                }
                if (problem)
                    Failure("拖出失败，可改用复制或另存");
            };
        }
    }
}
