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
        void Undo()
        {
            Commit();
            if (ink.Children.Count > 0)
            {
                var current = ink.Children[ink.Children.Count - 1];
                history.Push(current);
                ink.Children.Remove(current);
            }
            State();
        }
        void Redo()
        {
            if (history.Count > 0)
                ink.Children.Add(history.Pop());
            State();
        }
        void Number()
        {
            int n = 1;
            foreach (FrameworkElement child in ink.Children)
                if ((child.Tag as string) == "number")
                    n++;
            var label = Label(n.ToString(), ci == 7 || ci == 2 ? B("#111720") : Brushes.White,
                              n > 99 ? MarkerSize * .39 : MarkerSize * .53, true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var badge = Tile(label, color, MarkerSize * .5);
            badge.Width = badge.Height = MarkerSize;
            badge.Tag = "number";
            badge.BorderThickness = new Thickness(1);
            badge.BorderBrush = ci == 7 ? B("#66162438") : B("#F2FFFFFF");
            Put(ink, badge, Clamp(a.X - MarkerSize * .5, box.Left, box.Right - MarkerSize),
                Clamp(a.Y - MarkerSize * .5, box.Top, box.Bottom - MarkerSize));
            history.Clear();
            State();
        }
        static bool DispatchToButton(object source, Key key)
        {
            return source is Button && (key == Key.Enter || key == Key.Space);
        }
        void Keys(object s, KeyEventArgs e)
        {
            if (e.IsRepeat && (e.Key == Key.Enter || e.Key == Key.Escape || e.Key == Key.Space))
            {
                e.Handled = true;
                return;
            }
            if (review != null)
            {
                if (e.Key == Key.Tab || DispatchToButton(e.OriginalSource ?? Keyboard.FocusedElement, e.Key))
                    return;
                e.Handled = true;
                if (e.Key == Key.Escape)
                    EndReview(false);
                else if (e.Key == Key.Enter && !e.IsRepeat)
                    EndReview(true);
                return;
            }
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (edit != null)
                {
                    ink.Children.Remove(edit);
                    edit = null;
                    Focus();
                    State();
                }
                else
                    Close();
                return;
            }
            if (busy)
            {
                e.Handled = true;
                return;
            }
            if (DispatchToButton(e.OriginalSource ?? Keyboard.FocusedElement, e.Key))
                return;
            if (edit != null)
            {
                if (e.Key == Key.Enter)
                {
                    Commit();
                    e.Handled = true;
                }
                return;
            }
            if (op != 0 || moving)
                return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl && e.Key == Key.A)
            {
                Full(screenArea);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None && SelectKeyboardWindow())
            {
                e.Handled = true;
                return;
            }
            if (box.Width == 0)
                return;
            if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down)
            {
                int amount = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
                Nudge(e.Key == Key.Left    ? -amount
                      : e.Key == Key.Right ? amount
                                           : 0,
                      e.Key == Key.Up     ? -amount
                      : e.Key == Key.Down ? amount
                                          : 0,
                      ctrl);
                e.Handled = true;
                return;
            }
            if (ctrl)
            {
                if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                    Redo();
                else if (e.Key == Key.Z)
                    Undo();
                else if (e.Key == Key.Y)
                    Redo();
                else if (e.Key == Key.S)
                    Save();
                else if (e.Key == Key.C)
                    Copy();
                else
                    return;
            }
            else if (e.Key == Key.Enter)
                Finish();
            else if (e.Key == Key.F)
                Pin();
            else if (e.Key == Key.E)
                ReadSelection();
            else if (e.Key == Key.L && !e.IsRepeat && Keyboard.Modifiers == ModifierKeys.None)
                StartScroll();
            else if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.None && !e.IsRepeat)
                ScanPrivacy();
            else if (Keyboard.Modifiers == ModifierKeys.None)
            {
                var n = Array.IndexOf(keys, e.Key.ToString());
                if (n < 0)
                    return;
                Change(n);
            }
            else
                return;
            e.Handled = true;
        }
        public static void ClipboardImage(BitmapSource b)
        {
            using (var stream = new MemoryStream())
            {
                Encode(b, stream);
                stream.Position = 0;
                using (var bmp = new G.Bitmap(stream)) using (
                    var rgb =
                        bmp.Clone(new R(0, 0, bmp.Width, bmp.Height), G.Imaging.PixelFormat.Format24bppRgb))
                {
                    stream.Position = 0;
                    var data = new F.DataObject();
                    data.SetImage(rgb);
                    data.SetData("PNG", false, stream);
                    F.Clipboard.SetDataObject(data, true, 8, 45);
                }
            }
        }
        void Failure(string message)
        {
            status.Text = message;
            tag.Measure(new Size(double.PositiveInfinity, 80));
            Put(ui, tag, Clamp(box.Left, 6, Width - tag.DesiredSize.Width - 6),
                Clamp(box.Top + 10, 6, Height - tag.DesiredSize.Height - 6));
        }
        Action<BitmapSource> writeImage = ClipboardImage;
        void Finish()
        {
            Close();
        }
        public void Copy()
        {
            if (busy)
                return;
            try
            {
                var image = Result();
                writeImage(image);
                Recent.Add(image);
            }
            catch (Exception ex)
            {
                if (writeImage == ClipboardImage)
                    Error(ex);
                ReportCopyFailure();
                return;
            }
            Finish();
        }
        void Pin()
        {
            if (busy)
                return;
            var b = Result();
            // Detach from the full desktop buffer before retaining a small crop.
            var crop = new WriteableBitmap(b);
            crop.Freeze();
            DisplayPin(crop, t, k, MonitorAt(new Point(box.X + box.Width / 2, box.Y + box.Height / 2)), Left,
                       Top, box);
            Recent.Add(crop);
            Close();
        }
        static bool TryClipboard(BitmapSource b, Action<BitmapSource> write)
        {
            try
            {
                write(b);
                return true;
            }
            catch (Exception ex)
            {
                if (write == ClipboardImage)
                    Error(ex);
                return false;
            }
        }
        static void DisplayPin(BitmapSource crop, Skin t, double k, Rect work, double left, double top,
                               Rect box)
        {
            var pin = new Window();
            Base(pin);
            pin.ShowActivated = false;
            var frame = new Grid { Margin = new Thickness(7), ClipToBounds = true };
            frame.Children.Add(new Image { Source = crop, Stretch = Stretch.Fill });
            frame.Children.Add(new Border { BorderBrush = t.line, BorderThickness = new Thickness(1),
                                            IsHitTestVisible = false });
            double zoom = Math.Min(1, Math.Min((work.Width - 16) * k / crop.PixelWidth,
                                               (work.Height - 16) * k / crop.PixelHeight));
            Action<double> resize = z =>
            {
                zoom = Clamp(z, Math.Min(1, Math.Max(42 * k / crop.PixelWidth, 40 * k / crop.PixelHeight)),
                             Math.Min(5, Math.Min((work.Width - 16) * k / crop.PixelWidth,
                                                  (work.Height - 16) * k / crop.PixelHeight)));
                pin.Width = crop.PixelWidth * zoom / k + 14;
                pin.Height = crop.PixelHeight * zoom / k + 14;
                pin.Left = Clamp(pin.Left, left + work.Left, left + work.Right - pin.Width);
                pin.Top = Clamp(pin.Top, top + work.Top, top + work.Bottom - pin.Height);
            };
            pin.Left = left + box.Left - 7;
            pin.Top = top + box.Top - 7;
            resize(zoom);
            var result = Label("", Brushes.White, 11);
            result.HorizontalAlignment = HorizontalAlignment.Center;
            var flash = Tile(result, B("#ED202630"), 6, 5, 4);
            flash.IsHitTestVisible = false;
            flash.HorizontalAlignment = HorizontalAlignment.Center;
            flash.VerticalAlignment = VerticalAlignment.Center;
            flash.Visibility = Visibility.Collapsed;
            frame.Children.Add(flash);
            var feedback = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            feedback.Tick += delegate
            {
                feedback.Stop();
                flash.Visibility = Visibility.Collapsed;
            };
            pin.Closed += delegate
            {
                feedback.Stop();
            };
            Action duplicate = () =>
            {
                result.Text = TryClipboard(crop, ClipboardImage) ? "已复制" : "复制失败，请重试";
                flash.Visibility = Visibility.Visible;
                feedback.Stop();
                feedback.Start();
            };
            var copy = t.Btn(Icon("copy", t.text, 16), duplicate, "复制贴图", "Ctrl + C", 29, 28);
            var close = t.Btn(Icon("close", t.text, 16), () => pin.Close(), "关闭贴图", "Esc", 29, 28);
            var actions = t.Panel(Row(copy, close), 9, 3);
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            actions.VerticalAlignment = VerticalAlignment.Top;
            actions.Margin = new Thickness(4);
            actions.Visibility = Visibility.Hidden;
            frame.Children.Add(actions);
            System.Windows.Controls.Panel.SetZIndex(flash, 1);
            pin.Content = frame;
            pin.Cursor = Cursors.SizeAll;
            pin.MouseEnter += delegate
            {
                if (pin.Width > 88 && pin.Height > 58)
                    actions.Visibility = Visibility.Visible;
            };
            pin.MouseLeave += delegate
            {
                actions.Visibility = Visibility.Hidden;
            };
            pin.MouseLeftButtonDown += (sender, e) =>
            {
                if (!actions.IsMouseOver)
                {
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                    {
                        try
                        {
                            DragExport.Send(pin, crop);
                        }
                        catch (Exception ex)
                        {
                            Error(ex);
                        }
                    }
                    else if (e.ClickCount == 2)
                        pin.Close();
                    else
                        pin.DragMove();
                }
            };
            pin.MouseRightButtonDown += delegate
            {
                pin.Close();
            };
            pin.MouseWheel += (sender, e) => resize(zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12));
            pin.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key == Key.Escape)
                    pin.Close();
                if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
                    duplicate();
            };
            pin.Show();
        }
    }
}
