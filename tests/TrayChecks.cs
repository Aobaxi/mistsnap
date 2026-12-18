using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using G = System.Drawing;
using IO = System.IO.Path;
using R = System.Drawing.Rectangle;

partial class Mist
{
    partial class Shot
    {
        static Button Setting(Border page, string title)
        {
            foreach (var child in ((StackPanel)page.Child).Children)
            {
                var b = child as Button;
                if (b != null && AutomationProperties.GetName(b) == title)
                    return b;
            }
            throw new InvalidOperationException(title);
        }

        static void CheckTray()
        {
            var original = behavior;
            var path = IO.Combine(IO.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                Require(!Uses(Option.HideTray), "tray enabled by default");
                using (var icon = G.Icon.ExtractAssociatedIcon(exe))
                    Require(icon != null && icon.Width >= 16, "embedded tray icon");

                for (int seconds = 1; seconds <= 10; seconds++)
                {
                    using (var icon = TrayNumber(seconds))
                    using (var bitmap = icon.ToBitmap())
                    {
                        int dark = 0, light = 0;
                        for (int y = 6; y < 26; y++)
                            for (int x = 6; x < 26; x++)
                            {
                                var pixel = bitmap.GetPixel(x, y);
                                if (pixel.A > 200 && pixel.R < 110)
                                    dark++;
                                if (pixel.A > 200 && pixel.R > 200)
                                    light++;
                            }
                        Require(dark > 20 && light > 20, "tray countdown contrast");
                    }
                }
                for (int n = 0; n < 64; n++)
                {
                    File.WriteAllText(path, n.ToString());
                    Require((int)ReadOptions(path) == n, "tray migration preserves prior flags");
                }
                File.WriteAllText(path, "128");
                Require(ReadOptions(path) == Standard, "reject unsupported flags");
                var old = Standard | Option.Fade | Option.Tuck;
                ActivateOptions(old);
                bool visible = true;
                var page = BehaviorPage(new Skin(true), delegate {},
                    (flag, on) =>
                    {
                        Require(flag == Option.HideTray, "tray switch");
                        ChangeTray(on, v => visible = v, next => WriteOptions(path, next));
                    });
                var toggle = Setting(page, "显示托盘图标");
                Require(AutomationProperties.GetItemStatus(toggle) == "开启", "default switch");
                Press(toggle);
                Require(!visible && AutomationProperties.GetItemStatus(toggle) == "关闭" &&
                        ReadOptions(path) == (old | Option.HideTray), "hide and persist");
                ActivateOptions(ReadOptions(path));
                var restored = BehaviorPage(new Skin(false), delegate {}, delegate {});
                Require(AutomationProperties.GetItemStatus(Setting(restored, "显示托盘图标")) == "关闭",
                        "hidden on restart");
                Press(toggle);
                Require(visible && ReadOptions(path) == old, "restore without changing other flags");
                bool failed = false;
                try
                {
                    ChangeTray(true, v => visible = v, next => { throw new IOException("simulation"); });
                }
                catch (IOException)
                {
                    failed = true;
                }
                Require(failed && visible && behavior == old, "tray rollback");
                var work = new R(-1920, 0, 1920, 1040);
                var size = new Size(232, 356);
                var bottom = TrayMenuPosition(new G.Point(-5, 1060), work, size, 1.25);
                var top = TrayMenuPosition(new G.Point(-1910, 6), work, size, 1.25);
                Require(bottom.X == -232 && bottom.Y + size.Height <= 832 && top.X == -1536 &&
                        top.Y >= 6 / 1.25 && top.Y + size.Height <= 832, "tray menu placement");
            }
            finally
            {
                ActivateOptions(original);
                File.Delete(path);
                File.Delete(path + ".bak");
            }
        }
    }
}
