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
    sealed class RecentEntry
    {
        public byte[] Png;
        public int Width, Height;
        public string Time;
        public BitmapSource Image(bool thumb)
        {
            using (var stream = new MemoryStream(Png, false))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (thumb)
                {
                    if (Width >= Height)
                        bitmap.DecodePixelWidth = 100;
                    else
                        bitmap.DecodePixelHeight = 70;
                }
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }
    }
    static class Recent
    {
        public static readonly List<RecentEntry> Items = new List<RecentEntry>();
        const int Limit = 24 * 1024 * 1024;
        static int bytes;
        public static void Forget(RecentEntry item)
        {
            if (!Items.Remove(item))
                return;
            bytes -= item.Png.Length;
            Array.Clear(item.Png, 0, item.Png.Length);
        }
        public static void Clear()
        {
            while (Items.Count != 0)
                Forget(Items[Items.Count - 1]);
        }
        public static void Add(BitmapSource image)
        {
            if (!Uses(Option.Recent) || image == null)
                return;
            try
            {
                using (var output = new MemoryStream())
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(image));
                    png.Save(output);
                    if (output.Length > Limit)
                        return;
                    var entry =
                        new RecentEntry { Png = output.ToArray(), Width = image.PixelWidth,
                                          Height = image.PixelHeight, Time = DateTime.Now.ToString("HH:mm") };
                    while (Items.Count > 0 && (bytes + entry.Png.Length > Limit || Items.Count >= 6))
                        Forget(Items[Items.Count - 1]);
                    Items.Insert(0, entry);
                    bytes += entry.Png.Length;
                }
            }
            catch (Exception e)
            {
                Error(e);
            }
        }
    }
    static Border RecentPage(Skin t, Action back, Action reload, Action<BitmapSource> copy)
    {
        var list = new StackPanel { Width = MenuWidth };
        var head = Label("最近截图", t.text, 12);
        bool arm = false;
        var clear = Label("清空", t.muted, 11);
        var wipe = t.Btn(clear,
                         () =>
                         {
                             if (!arm)
                             {
                                 clear.Text = "确认清空";
                                 arm = true;
                                 return;
                             }
                             Recent.Clear();
                             reload();
                         },
                         "清空历史", null, 60, 26, null, 7);
        wipe.IsEnabled = Recent.Items.Count != 0;
        var top = Line(Row(t.Btn(Icon("left", t.text, 16), back, "返回", null, 28, 28), Gap(2), head), wipe);
        top.Margin = new Thickness(0, 0, 2, 0);
        list.Children.Add(top);
        list.Children.Add(Divider(t));
        if (Recent.Items.Count == 0)
        {
            var empty = Label("暂无截图", t.muted, 12);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Height = 30;
            empty.Margin = new Thickness(0, 14, 0, 0);
            list.Children.Add(empty);
        }
        foreach (RecentEntry clip in Recent.Items)
        {
            var entry = clip;
            var image =
                new Image { Source = entry.Image(true), Width = 44, Height = 32, Stretch = Stretch.Uniform };
            var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            details.Children.Add(Label(entry.Width + " × " + entry.Height, t.text, 12));
            details.Children.Add(Label(entry.Time, t.muted, 11));
            var row = Row();
            row.Children.Add(t.Btn(Row(Gap(5), Tile(image, t.sub, 5, 2, 1), Gap(8), details),
                                   () =>
                                   {
                                       try
                                       {
                                           copy(entry.Image(false));
                                       }
                                       catch (Exception err)
                                       {
                                           Error(err);
                                           head.Text = "复制失败";
                                       }
                                   },
                                   "复制此图", "", 154, 44, null, 7));
            row.Children.Add(Gap(4));
            row.Children.Add(t.Btn(Icon("close", t.muted, 14),
                                   () =>
                                   {
                                       Recent.Forget(entry);
                                       reload();
                                   },
                                   "移出历史", "", 30, 30));
            list.Children.Add(row);
        }
        list.Children.Add(Divider(t));
        var footer = Label("点击复制 · 最多 6 张 · 退出即清空", t.muted, 11);
        footer.HorizontalAlignment = HorizontalAlignment.Center;
        footer.Margin = new Thickness(0, 4, 0, 4);
        list.Children.Add(footer);
        return t.Panel(list, 12, 5);
    }
}
