using System;
using System.Windows;
using F = System.Windows.Forms;
using G = System.Drawing;
using R = System.Drawing.Rectangle;

partial class Mist
{
    F.NotifyIcon tray;
    const string TrayHint = "浮光 MistSnap · 左键截图 · 右键菜单";
    G.Icon trayImage, countImage;

    void AttachTray()
    {
        Closed += delegate { RemoveTray(); };
        try
        {
            SetTrayVisible(!Uses(Option.HideTray));
        }
        catch (Exception error)
        {
            // A missing shell must not prevent capture or hotkey registration.
            Error(error);
        }
    }

    void SetTrayVisible(bool visible)
    {
        if (!visible)
        {
            RemoveTray();
            return;
        }
        if (tray != null)
            return;

        try
        {
            trayImage = G.Icon.ExtractAssociatedIcon(exe);
            if (trayImage == null)
                throw new InvalidOperationException("Missing application icon");
            tray = new F.NotifyIcon();
            tray.Icon = trayImage;
            tray.Text = TrayHint;
            tray.MouseUp += TrayMouseUp;
            tray.Visible = true;
        }
        catch
        {
            RemoveTray();
            throw;
        }
    }

    void RemoveTray()
    {
        if (tray != null)
        {
            tray.MouseUp -= TrayMouseUp;
            tray.Dispose();
            tray = null;
        }
        if (trayImage != null)
        {
            trayImage.Dispose();
            trayImage = null;
        }
        if (countImage != null)
        {
            countImage.Dispose();
            countImage = null;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32")]
    static extern bool DestroyIcon(IntPtr icon);

    static G.Icon TrayNumber(int seconds)
    {
        using (var image = new G.Bitmap(32, 32))
        using (var graphics = G.Graphics.FromImage(image))
        using (var font = new G.Font("Segoe UI", seconds >= 10 ? 20 : 24, G.FontStyle.Bold, G.GraphicsUnit.Pixel))
        using (var ink = new G.SolidBrush(G.Color.FromArgb(32, 47, 62)))
        using (var centered = new G.StringFormat {
            Alignment = G.StringAlignment.Center, LineAlignment = G.StringAlignment.Center,
            FormatFlags = G.StringFormatFlags.NoWrap
        })
        {
            graphics.SmoothingMode = G.Drawing2D.SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = G.Text.TextRenderingHint.AntiAliasGridFit;
            graphics.FillEllipse(ink, 0, 0, 31, 31);
            graphics.FillEllipse(G.Brushes.White, 1, 1, 29, 29);
            graphics.DrawString(seconds.ToString(), font, ink, new G.RectangleF(-2, -1, 36, 32), centered);
            var handle = image.GetHicon();
            try
            {
                using (var borrowed = G.Icon.FromHandle(handle))
                    return (G.Icon)borrowed.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
    }

    void TrayCountdown(int seconds)
    {
        if (tray == null)
            return;
        G.Icon next = null;
        try
        {
            tray.Text = seconds > 0 ? "浮光 · " + seconds + " 秒后截图 · 单击取消" : TrayHint;
            next = seconds > 0 ? TrayNumber(seconds) : null;
            tray.Icon = next ?? trayImage;
            var old = countImage;
            countImage = next;
            next = null;
            if (old != null)
                old.Dispose();
        }
        catch (Exception error)
        {
            // Timer feedback is optional. Never block a pending capture.
            if (next != null)
                next.Dispose();
            Error(error);
        }
    }

    static void ChangeTray(bool hidden, Action<bool> show, Action<Option> persist)
    {
        bool previous = !Uses(Option.HideTray);
        show(!hidden);
        try
        {
            ChangeOption(Option.HideTray, hidden, persist);
        }
        catch
        {
            show(previous);
            throw;
        }
    }

    void TrayMouseUp(object sender, F.MouseEventArgs e)
    {
        if (e.Button != F.MouseButtons.Left && e.Button != F.MouseButtons.Right)
            return;
        var cursor = F.Cursor.Position;
        bool right = e.Button == F.MouseButtons.Right;
        // Finish processing the shell notification before opening a WPF window.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (tray != sender || IsMouseCaptured || Dispatcher.HasShutdownStarted)
                return;
            if (countdown != null)
            {
                ClearCountdown();
                return;
            }
            if (active)
                return;
            if (right)
            {
                Menu(cursor);
                return;
            }
            if (menu != null)
                Dismiss();
            var prior = GetForegroundWindow();
            // Give Explorer a chance to close its overflow panel before sampling.
            if (IsVisible)
                SetForegroundWindow(H(this));
            Capture(0, null, prior);
        }));
    }

    static Point TrayMenuPosition(G.Point pointer, R work, Size size, double dpi)
    {
        double left = pointer.X / dpi - size.Width / 2;
        double top = pointer.Y / dpi - size.Height - 4;
        if (top < work.Top / dpi)
            top = pointer.Y / dpi + 4;
        return new Point(Clamp(left, work.Left / dpi, work.Right / dpi - size.Width),
                         Clamp(top, work.Top / dpi, work.Bottom / dpi - size.Height));
    }
}
