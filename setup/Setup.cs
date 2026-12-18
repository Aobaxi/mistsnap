// Build with .NET Framework 4.8 csc, /target:winexe, /codepage:65001.
// Compile once without payloads for a small uninstaller. Embed it as
// MistSnap.Uninstall.exe alongside MistSnap.exe in a second build.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using IO = System.IO.Path;

[assembly:AssemblyTitle("浮光 MistSnap 安装程序")]
[assembly:AssemblyProduct("MistSnap Setup")]
[assembly:AssemblyCompany("MistSnap")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.0")]

namespace MistSnapSetup
{
internal class SetupException : Exception
{
    public SetupException(string text) : base(text) {}
}

// Only this adapter touches HKCU. Tests use an in-memory implementation.
internal abstract class Registration : IDisposable
{
    internal const string Signature = "MistSnap.Setup/91fa/v1";
    internal const string Owner = "MistSnapOwner";
    internal const string Start = "MistSnap91fa";
    internal abstract bool Exists { get; }
    internal abstract object Read(string name);
    internal abstract void Set(string name, object value);
    internal abstract void Create();
    internal abstract void Remove();
    internal abstract string Startup { get; }
    internal abstract void RemoveStartup(string expected);
    public abstract void Dispose();
}

internal sealed class CurrentUser : Registration
{
    const string Root = @"Software\Microsoft\Windows\CurrentVersion\";
    const string Key = Root + @"Uninstall\MistSnap_91fa";
    readonly string[] ownedValues = {
        "DisplayName", "DisplayVersion",     "UninstallString", "Publisher",
        "DisplayIcon", "NoModify",           "NoRepair",        "StartHash",
        "DesktopHash", "KeepStartup",        "AppHash",         "UninstallerHash",
        "PendingApp",  "PendingUninstaller", "InstallLocation", Owner
    };
    RegistryKey key;

    internal CurrentUser()
    {
        key = Registry.CurrentUser.OpenSubKey(Key, true);
    }
    internal override bool Exists
    {
        get {
            return key != null;
        }
    }
    internal override object Read(string name)
    {
        return key == null ? null
                           : key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }
    internal override void Set(string name, object value)
    {
        key.SetValue(name, value);
        key.Flush();
    }
    internal override void Create()
    {
        key = Registry.CurrentUser.CreateSubKey(Key);
        if (key.ValueCount != 0 || key.SubKeyCount != 0)
            throw new SetupException("系统里已有同名安装记录。为避免覆盖，安装已停止。");
        Set(Owner, Signature);
    }
    internal override void Remove()
    {
        foreach (string value in ownedValues)
            key.DeleteValue(value, false);
        bool empty = key.SubKeyCount == 0 && key.ValueCount == 0;
        Dispose();
        if (empty)
            Registry.CurrentUser.DeleteSubKey(Key, false);
    }
    internal override string Startup
    {
        get {
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(Root + "Run")) return run == null
                ? null
                : run.GetValue(Start, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }
    }
    internal override void RemoveStartup(string expected)
    {
        if (!String.Equals(Startup, expected, StringComparison.OrdinalIgnoreCase))
            return;
        using (RegistryKey run = Registry.CurrentUser.OpenSubKey(Root + "Run", true))
        {
            if (run != null &&
                String.Equals(run.GetValue(Start, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
                                  as string,
                              expected, StringComparison.OrdinalIgnoreCase))
                run.DeleteValue(Start, false);
        }
    }
    public override void Dispose()
    {
        if (key != null)
        {
            key.Dispose();
            key = null;
        }
    }
}

internal sealed class Locations
{
    internal readonly string Home, App, Uninstaller, Menu, Desktop;
    internal Locations(string local, string programs, string desktop)
    {
        if (String.IsNullOrWhiteSpace(local) || String.IsNullOrWhiteSpace(programs))
            throw new SetupException("找不到当前用户的应用目录或开始菜单。请检查系统文件夹设置。");
        Home = IO.Combine(local, "MistSnap");
        App = IO.Combine(Home, "MistSnap.exe");
        Uninstaller = IO.Combine(Home, "MistSnap.Uninstall.exe");
        Menu = IO.Combine(programs, "浮光 MistSnap.lnk");
        Desktop = String.IsNullOrWhiteSpace(desktop) ? null : IO.Combine(desktop, "浮光 MistSnap.lnk");
    }
    internal static Locations ForCurrentUser()
    {
        return new Locations(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                             Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                             Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    }
}

// Native shell links. No cmd, PowerShell or script host.
internal static class Shortcut
{
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink
    {
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),
     Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath(IntPtr p, int size, IntPtr data, uint flags);
        void GetIDList(out IntPtr id);
        void SetIDList(IntPtr id);
        void GetDescription(IntPtr text, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory(IntPtr path, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
        void GetArguments(IntPtr args, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation(IntPtr path, int size, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    internal static void Save(string path, Locations target)
    {
        IShellLinkW link = (IShellLinkW) new ShellLink();
        try
        {
            link.SetPath(target.App);
            link.SetWorkingDirectory(target.Home);
            link.SetDescription("浮光 MistSnap");
            link.SetIconLocation(target.App, 0);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(path, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }
}

internal sealed class Installer
{
    internal static readonly Assembly Self = Assembly.GetExecutingAssembly();
    internal const string CloseApp = "浮光或安装文件正在使用中。请保存截图，右键悬浮球退出浮光后重试。";
    const string UnsafePath = "安装位置包含链接或同名文件夹。为保护现有文件，操作已停止。";
    readonly Locations loc;
    readonly Registration reg;

    internal Installer(Locations locations, Registration registration)
    {
        loc = locations;
        reg = registration;
    }

    internal static string Digest(string path)
    {
        using (SHA256 sha = SHA256.Create()) using (
            Stream stream = File.OpenRead(path)) return Convert.ToBase64String(sha.ComputeHash(stream));
    }

    static bool Same(string a, string b)
    {
        return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsLink(string path)
    {
        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }

    static void CheckHome(string path)
    {
        if (File.Exists(path) || (Directory.Exists(path) && IsLink(path)))
            throw new SetupException(UnsafePath);
    }

    void CheckRegistration()
    {
        if (!reg.Exists)
            return;
        if (!Object.Equals(reg.Read(Registration.Owner), Registration.Signature) ||
            (reg.Read("InstallLocation") != null && !Same(reg.Read("InstallLocation") as string, loc.Home)))
            throw new SetupException("同名安装记录与当前目录不匹配。为保护现有文件，操作已停止。");
    }

    static Version Identity(string path, bool app)
    {
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        Version version;
        if (!String.Equals(info.CompanyName, "MistSnap", StringComparison.Ordinal) ||
            !String.Equals(info.ProductName, app ? "MistSnap" : "MistSnap Setup", StringComparison.Ordinal) ||
            !String.Equals(info.FileDescription, app ? "浮光 MistSnap" : "浮光 MistSnap 安装程序",
                           StringComparison.Ordinal) ||
            !Version.TryParse(info.FileVersion, out version) || version <= new Version(0, 0, 0, 0))
            throw new SetupException("无法确认 " + IO.GetFileName(path) +
                                     " 的版本。请先备份并移走同名文件，再重试。");
        return version;
    }

    static void CheckUnlocked(string path)
    {
        try
        {
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {}
        }
        catch (IOException)
        {
            throw new SetupException(CloseApp);
        }
    }

    void CanReplace(string path, bool app, Version incoming)
    {
        if (Directory.Exists(path))
            throw new SetupException(UnsafePath);
        if (!File.Exists(path))
            return;
        if (IsLink(path))
            throw new SetupException(UnsafePath);
        if (Identity(path, app) > incoming)
            throw new SetupException("当前版本较新。请使用最新安装包，以免降级。");
        CheckUnlocked(path);
        if (!reg.Exists ||
            !Owned(path, app ? "AppHash" : "UninstallerHash", app ? "PendingApp" : "PendingUninstaller"))
            throw new SetupException("检测到独立版本或已修改的程序。请先将 " + IO.GetFileName(path) +
                                     " 移出安装目录。");
    }

    static string Stage(string home, string name, bool allowSelf)
    {
        string path = IO.Combine(home, ".mist-" + Guid.NewGuid().ToString("N") + ".tmp");
        Stream input = Self.GetManifestResourceStream(name);
        if (input == null && allowSelf)
            input = File.OpenRead(Self.Location);
        if (input == null)
            throw new SetupException("安装包中缺少主程序。请重新获取完整的安装包。");
        using (input) using (FileStream output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            try
            {
                input.CopyTo(output);
                output.Flush(true);
            }
            catch
            {
                output.Close();
                File.Delete(path);
                throw;
            }
        }
        return path;
    }

    void Replace(string staged, string path, bool app, Version version)
    {
        CanReplace(path, app, version);
        if (File.Exists(path))
            File.Replace(staged, path, null);
        else
            File.Move(staged, path);
    }

    // A shortcut is ours only if we created it and its content is unchanged.
    bool MakeShortcut(string path, string key)
    {
        if (path == null || Directory.Exists(path))
            return false;
        if (File.Exists(path))
            return !IsLink(path) && Object.Equals(reg.Read(key), Digest(path));
        string parent = IO.GetDirectoryName(path);
        Directory.CreateDirectory(parent);
        string temp = IO.Combine(parent, ".mist-" + Guid.NewGuid().ToString("N") + ".lnk");
        try
        {
            Shortcut.Save(temp, loc);
            reg.Set(key, Digest(temp));
            File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        return true;
    }

    bool TryShortcut(string path, string key)
    {
        // A redirected desktop or a missing shell should not undo a usable installation.
        try
        {
            return MakeShortcut(path, key);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (COMException)
        {
            return false;
        }
    }

    internal string Install(bool desktop)
    {
        CheckRegistration();
        CheckHome(loc.Home);
        Directory.CreateDirectory(loc.Home);
        string app = null, helper = null;
        try
        {
            app = Stage(loc.Home, "MistSnap.exe", false);
            helper = Stage(loc.Home, "MistSnap.Uninstall.exe", true);
            Version version = Identity(app, true), helperVersion = Identity(helper, false);
            CanReplace(loc.App, true, version);
            CanReplace(loc.Uninstaller, false, helperVersion);
            if (!reg.Exists)
                reg.Create();
            reg.Set("InstallLocation", loc.Home);
            if (reg.Read("KeepStartup") == null)
                reg.Set("KeepStartup", Same(reg.Startup, Quote(loc.App)) ? 1 : 0);

            // Keep both generations recognizable across a power loss during an upgrade.
            string appHash = Digest(app), helperHash = Digest(helper);
            reg.Set("PendingApp", appHash);
            reg.Set("PendingUninstaller", helperHash);
            Replace(helper, loc.Uninstaller, false, helperVersion);
            helper = null;
            reg.Set("UninstallerHash", helperHash);
            reg.Set("UninstallString", Quote(loc.Uninstaller) + " --uninstall");
            reg.Set("Publisher", "MistSnap");
            reg.Set("NoModify", 1);
            reg.Set("NoRepair", 1);
            reg.Set("DisplayName", "浮光 MistSnap");
            Replace(app, loc.App, true, version);
            app = null;
            reg.Set("AppHash", appHash);
            reg.Set("DisplayIcon", Quote(loc.App) + ",0");
            reg.Set("DisplayVersion", version.ToString(version.Build < 0 ? 2 : 3));
            bool menuCreated = TryShortcut(loc.Menu, "StartHash");
            bool desktopCreated = !desktop || TryShortcut(loc.Desktop, "DesktopHash");
            if (!menuCreated || !desktopCreated)
                return "未创建部分快捷方式。请检查同名文件或文件夹权限。";
            return "现在可以启动浮光了。";
        }
        finally
        {
            if (app != null && File.Exists(app))
                File.Delete(app);
            if (helper != null && File.Exists(helper))
                File.Delete(helper);
        }
    }

    internal static string Quote(string path)
    {
        return "\"" + path + "\"";
    }

    bool Owned(string path, string key, string pending)
    {
        if (IsLink(path))
            return false;
        string hash = Digest(path);
        return Object.Equals(reg.Read(key), hash) ||
               (pending != null && Object.Equals(reg.Read(pending), hash));
    }

    bool RemoveShortcut(string path, string key)
    {
        if (path == null || !File.Exists(path) || reg.Read(key) == null)
            return true;
        if (!Owned(path, key, null))
            return false;
        File.Delete(path);
        return true;
    }

    internal string Uninstall()
    {
        CheckRegistration();
        if (!reg.Exists)
            throw new SetupException("没有找到当前用户的安装记录。未删除任何文件。");
        CheckHome(loc.Home);
        bool keep = false;
        if (File.Exists(loc.App))
        {
            if (Owned(loc.App, "AppHash", "PendingApp"))
            {
                CheckUnlocked(loc.App);
                File.Delete(loc.App);
            }
            else
                keep = true;
        }
        if (!keep && Object.Equals(reg.Read("KeepStartup"), 0))
            reg.RemoveStartup(Quote(loc.App));
        if (!RemoveShortcut(loc.Menu, "StartHash"))
            keep = true;
        if (!RemoveShortcut(loc.Desktop, "DesktopHash"))
            keep = true;
        bool removeHelper =
            File.Exists(loc.Uninstaller) && Owned(loc.Uninstaller, "UninstallerHash", "PendingUninstaller");
        if (!removeHelper && File.Exists(loc.Uninstaller))
            keep = true;
        reg.Remove();
        if (removeHelper)
        {
            // An active image cannot be deleted. Move it to the system temp folder
            // when possible instead of scheduling a script or requiring elevation.
            try
            {
                if (Same(Self.Location, loc.Uninstaller))
                {
                    string temp = IO.GetTempPath();
                    if (!Same(IO.GetPathRoot(temp), IO.GetPathRoot(loc.Home)))
                        keep = true;
                    else
                        File.Move(loc.Uninstaller,
                                  IO.Combine(temp, "MistSnap-" + Guid.NewGuid().ToString("N") + ".exe"));
                }
                else
                    File.Delete(loc.Uninstaller);
            }
            catch (IOException)
            {
                keep = true;
            }
            catch (UnauthorizedAccessException)
            {
                keep = true;
            }
        }
        // The folder can predate installation and contain user data. Never delete it.
        return keep ? "设置、截图和未能确认归属或正在使用的文件已保留。" : "你的设置和截图均已保留。";
    }
}

internal sealed class SetupWindow : Window
{
    readonly Locations loc;
    readonly bool removing, dark;
    readonly Brush ink, subtle, surface, edge;
    readonly TextBlock heading, infoTitle, status;
    readonly Button primary, close;
    readonly CheckBox desktop;
    bool busy, done;

    internal SetupWindow(Locations locations, bool uninstall, bool darkMode)
    {
        loc = locations;
        removing = uninstall;
        dark = darkMode;
        ink = Tone("#202024", "#F5F5F6");
        subtle = Tone("#5A5C64", "#C4C4C9");
        edge = Tone("#1B121218", "#24FFFFFF");
        surface = Tone("#ACFFFFFF", "#1AFFFFFF");
        Title = removing ? "卸载浮光" : "安装浮光";
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Width = 464;
        SizeToContent = SizeToContent.Height;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Background = Tone("#F2F3F6", "#202024");
        SourceInitialized += delegate
        {
            SetBackdrop();
        };
        Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = busy;
        };

        StackPanel layout = new StackPanel { Margin = new Thickness(30, 27, 30, 26) };
        Content = layout;
        DockPanel brand = new DockPanel();
        using (System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(Installer.Self.Location))
        {
            if (icon != null)
            {
                Icon = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                brand.Children.Add(new Image { Source = Icon, Width = 48, Height = 48,
                                               Margin = new Thickness(0, 0, 15, 0) });
            }
        }
        StackPanel body = new StackPanel();
        heading = LabelText(Title, 24, ink);
        heading.FontWeight = FontWeights.SemiBold;
        TextBlock description = LabelText("MistSnap", 13, subtle);
        description.Margin = new Thickness(1, 2, 0, 0);
        body.Children.Add(heading);
        body.Children.Add(description);
        brand.Children.Add(body);
        layout.Children.Add(brand);

        StackPanel info = new StackPanel();
        infoTitle = LabelText(removing ? "将移除程序和安装时创建的快捷方式" : "仅为当前用户安装", 14, ink);
        infoTitle.FontWeight = FontWeights.SemiBold;
        info.Children.Add(infoTitle);
        TextBlock path = LabelText(loc.Home, 13, subtle);
        path.Margin = new Thickness(0, 6, 0, 0);
        path.ToolTip = loc.Home;
        info.Children.Add(path);
        layout.Children.Add(
            new Border { Child = info, Background = surface, CornerRadius = new CornerRadius(10),
                         Padding = new Thickness(16, 13, 16, 14), BorderBrush = edge,
                         BorderThickness = new Thickness(1), Margin = new Thickness(0, 24, 0, 15) });

        desktop = new CheckBox { Content = "创建桌面快捷方式",
                                 Foreground = ink,
                                 FontSize = 14,
                                 VerticalContentAlignment = VerticalAlignment.Center,
                                 Cursor = Cursors.Hand,
                                 Margin = new Thickness(2, 0, 0, 0),
                                 IsChecked = false };
        if (loc.Desktop == null || File.Exists(loc.Desktop))
        {
            desktop.Content = loc.Desktop == null ? "桌面目录不可用" : "保留现有桌面快捷方式";
            desktop.IsChecked = loc.Desktop != null;
            desktop.IsEnabled = false;
        }
        if (!removing)
            layout.Children.Add(desktop);
        status = LabelText(removing ? "设置和截图会保留。" : "安装后可从开始菜单打开浮光。", 13, subtle);
        status.Margin = new Thickness(1, removing ? 0 : 8, 0, 0);
        status.MinHeight = 22;
        status.TextWrapping = TextWrapping.Wrap;
        layout.Children.Add(status);

        StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal,
                                              HorizontalAlignment = HorizontalAlignment.Right,
                                              Margin = new Thickness(0, 22, 0, 0) };
        close = ActionButton("取消", false);
        close.Click += delegate
        {
            Close();
        };
        close.IsCancel = true;
        primary = ActionButton(removing ? "卸载" : "安装", true);
        primary.IsDefault = true;
        primary.Click += delegate
        {
            BeginAction();
        };
        actions.Children.Add(close);
        actions.Children.Add(primary);
        layout.Children.Add(actions);
    }

    Brush Tone(string light, string night)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
    }

    static TextBlock LabelText(string text, double size, Brush foreground)
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = foreground,
                               TextWrapping = TextWrapping.Wrap };
    }

    Button ActionButton(string label, bool main)
    {
        Button button = new Button { Content = label,
                                     Foreground = main ? Tone("#FFFFFF", "#17171B") : ink,
                                     Background = main ? ink : surface,
                                     FontSize = 14,
                                     FontWeight = FontWeights.SemiBold,
                                     Width = 100,
                                     Height = 36,
                                     Margin = new Thickness(10, 0, 0, 0),
                                     Cursor = Cursors.Hand };
        FrameworkElementFactory shell = new FrameworkElementFactory(typeof(Border));
        shell.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        shell.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        shell.SetValue(Border.BorderBrushProperty, edge);
        shell.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        shell.AppendChild(content);
        button.Template = new ControlTemplate(typeof(Button)) { VisualTree = shell };
        button.MouseEnter += delegate
        {
            button.Opacity = 0.84;
        };
        button.MouseLeave += delegate
        {
            button.Opacity = 1;
        };
        button.PreviewMouseDown += delegate
        {
            button.Opacity = 0.68;
        };
        button.PreviewMouseUp += delegate
        {
            button.Opacity = 0.9;
        };
        return button;
    }

    void BeginAction()
    {
        if (busy)
            return;
        if (done)
        {
            if (!removing)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(loc.App) { UseShellExecute = false,
                                                                  WorkingDirectory = loc.Home });
                }
                catch (Exception)
                {
                    status.Text = "未能启动浮光。请从安装目录手动打开。";
                    return;
                }
            }
            Close();
            return;
        }

        bool link = desktop.IsEnabled && desktop.IsChecked == true;
        busy = true;
        close.IsEnabled = primary.IsEnabled = desktop.IsEnabled = false;
        primary.Opacity = close.Opacity = 0.55;
        status.Text = removing ? "正在卸载…" : "正在安装…";
        Thread worker = new Thread(new ThreadStart(delegate {
            string result;
            bool success = false;
            try
            {
                using (Mutex mutex = new Mutex(false, @"Local\MistSnap.Setup.91fa"))
                {
                    bool acquired;
                    try
                    {
                        acquired = mutex.WaitOne(0);
                    }
                    catch (AbandonedMutexException)
                    {
                        acquired = true;
                    }
                    if (!acquired)
                        throw new SetupException("另一个安装程序正在处理，请稍后重试。");
                    try
                    {
                        using (Registration settings = new CurrentUser())
                        {
                            Installer engine = new Installer(loc, settings);
                            result = removing ? engine.Uninstall() : engine.Install(link);
                            success = true;
                        }
                    }
                    finally
                    {
                        mutex.ReleaseMutex();
                    }
                }
            }
            catch (SetupException error)
            {
                result = error.Message;
            }
            catch (UnauthorizedAccessException)
            {
                result = "无法写入安装目录或系统设置。请检查文件权限和占用情况。";
            }
            catch (IOException)
            {
                result = "文件读写失败。请检查磁盘空间，退出浮光后重试。";
            }
            catch (Exception error)
            {
                result = "操作未完成，请重试。" + error.Message;
            }
            Dispatcher.BeginInvoke(new Action(delegate {
                busy = false;
                done = success;
                close.IsEnabled = primary.IsEnabled = true;
                close.Opacity = primary.Opacity = 1;
                status.Text = result;
                if (done)
                {
                    heading.Text = removing ? "卸载完成" : "浮光已安装";
                    infoTitle.Text = removing ? "原安装目录" : "安装目录";
                    desktop.Visibility = Visibility.Collapsed;
                    primary.Content = removing ? "完成" : "启动浮光";
                    close.Content = "关闭";
                    if (removing)
                        close.Visibility = Visibility.Collapsed;
                }
                else
                {
                    primary.Content = "重试";
                    desktop.IsEnabled = loc.Desktop != null && !File.Exists(loc.Desktop);
                }
            }));
        }));
        worker.IsBackground = true;
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Margins
    {
        internal int left, right, top, bottom;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int bytes);
    [DllImport("dwmapi.dll")]
    static extern int DwmExtendFrameIntoClientArea(IntPtr handle, ref Margins margins);

    void SetBackdrop()
    {
        if (SystemParameters.HighContrast)
            return;
        try
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            int theme = dark ? 1 : 0, mica = 2;
            DwmSetWindowAttribute(handle, 20, ref theme, 4);
            Margins glass = new Margins { left = -1, right = -1, top = -1, bottom = -1 };
            if (DwmSetWindowAttribute(handle, 38, ref mica, 4) == 0 &&
                DwmExtendFrameIntoClientArea(handle, ref glass) == 0)
            {
                HwndSource.FromHwnd(handle).CompositionTarget.BackgroundColor = Colors.Transparent;
                Background = Tone("#91F7F7FA", "#9B222226");
            }
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }
}

internal static class SelfTest
{
    sealed class MockRegistration : Registration
    {
        readonly Dictionary<string, object> data = new Dictionary<string, object>();
        internal string run;
        internal override bool Exists
        {
            get {
                return data.Count != 0;
            }
        }
        internal override object Read(string name)
        {
            return data.ContainsKey(name) ? data[name] : null;
        }
        internal override void Set(string name, object value)
        {
            data[name] = value;
        }
        internal override void Create()
        {
            Set(Owner, Signature);
        }
        internal override void Remove()
        {
            data.Clear();
        }
        internal override string Startup
        {
            get {
                return run;
            }
        }
        internal override void RemoveStartup(string expected)
        {
            if (run == expected)
                run = null;
        }
        public override void Dispose() {}
    }

    static void Require(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    static bool Blocked(Action task)
    {
        try
        {
            task();
        }
        catch (SetupException)
        {
            return true;
        }
        return false;
    }

    // No calls to ForCurrentUser, CurrentUser, Process.Start or application UI.
    internal static int Run()
    {
        string root = IO.Combine(IO.GetDirectoryName(Installer.Self.Location),
                                 ".selftest-" + Guid.NewGuid().ToString("N"));
        Locations target = new Locations(root, IO.Combine(root, "Menu"), IO.Combine(root, "Desktop"));
        MockRegistration mock = new MockRegistration();
        Installer engine = new Installer(target, mock);
        Directory.CreateDirectory(target.Home);
        Directory.CreateDirectory(IO.GetDirectoryName(target.Menu));
        Directory.CreateDirectory(IO.GetDirectoryName(target.Desktop));
        string prefs = IO.Combine(target.Home, "settings.json");
        string photo = IO.Combine(target.Home, "截图.png");
        File.WriteAllText(prefs, "user preferences");
        File.WriteAllText(photo, "user picture");
        File.WriteAllText(target.App, "unknown");
        Require(Blocked(delegate { engine.Install(false); }) && File.ReadAllText(target.App) == "unknown" &&
                    !mock.Exists,
                "preserve legacy executable");
        File.Delete(target.App);
        File.WriteAllText(target.Uninstaller, "unrelated file");
        Require(Blocked(delegate { engine.Install(false); }) &&
                    File.ReadAllText(target.Uninstaller) == "unrelated file" && !mock.Exists,
                "preserve unrelated helper");
        File.Delete(target.Uninstaller);
        // A portable build has matching version fields but no install receipt.
        using (Stream source = Installer.Self.GetManifestResourceStream("MistSnap.exe")) using (
            FileStream output = File.Create(target.App)) source.CopyTo(output);
        string portable = Installer.Digest(target.App);
        mock.run = Installer.Quote(target.App);
        Require(Blocked(delegate { engine.Install(false); }) && !mock.Exists &&
                    Installer.Digest(target.App) == portable && mock.run == Installer.Quote(target.App),
                "preserve an unregistered portable build");
        File.Delete(target.App);
        mock.run = null;
        mock.Set(Registration.Owner, "another program");
        Require(Blocked(delegate { engine.Install(true); }) && Blocked(delegate { engine.Uninstall(); }),
                "refuse another registration");
        mock.Remove();
        mock.Create();
        mock.Set("InstallLocation", root);
        Require(Blocked(delegate { engine.Install(false); }) && Blocked(delegate { engine.Uninstall(); }),
                "refuse alternate installation paths");
        mock.Remove();
        engine.Install(false);
        Require(File.Exists(target.App) && File.Exists(target.Uninstaller) && File.Exists(target.Menu) &&
                    !File.Exists(target.Desktop) &&
                    Object.Equals(mock.Read("UninstallString"),
                                  Installer.Quote(target.Uninstaller) + " --uninstall"),
                "install without desktop shortcut");
        string hash = Installer.Digest(target.App);
        using (File.Open(target.App, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Require(Blocked(delegate { engine.Install(true); }) &&
                        Blocked(delegate { engine.Uninstall(); }) && mock.Exists,
                    "preserve running app");
        }
        engine.Install(true);
        Require(Installer.Digest(target.App) == hash && File.Exists(target.Desktop),
                "repair and add shortcut");
        mock.run = Installer.Quote(target.App);
        mock.Set("AppHash", "previous generation");
        engine.Uninstall();
        Require(!mock.Exists && !File.Exists(target.App) && !File.Exists(target.Uninstaller) &&
                    !File.Exists(target.Desktop) && !File.Exists(target.Menu) && mock.run == null,
                "remove pending installation and its startup entry");
        mock.run = Installer.Quote(target.App);
        File.WriteAllText(target.Menu, "user shortcut");
        engine.Install(true);
        File.AppendAllText(target.Desktop, "changed");
        engine.Uninstall();
        Require(File.ReadAllText(target.Menu) == "user shortcut" && File.Exists(target.Desktop) &&
                    mock.run == Installer.Quote(target.App),
                "preserve existing startup and customized shortcuts");
        File.Delete(target.Menu);
        File.Delete(target.Desktop);
        mock.run = null;
        engine.Install(false);
        mock.run = Installer.Quote(target.App) + " --custom";
        engine.Uninstall();
        Require(!File.Exists(target.App) && mock.run.EndsWith("--custom"),
                "preserve custom startup arguments");
        engine.Install(false);
        File.AppendAllText(target.App, "changed");
        engine.Uninstall();
        Require(File.Exists(target.App) && mock.run.EndsWith("--custom"),
                "preserve changed executable and startup");
        Require(File.ReadAllText(prefs) == "user preferences" && File.ReadAllText(photo) == "user picture",
                "preserve preferences and captures");
        File.Delete(target.App);
        File.Delete(prefs);
        File.Delete(photo);
        Directory.Delete(IO.GetDirectoryName(target.Desktop));
        Directory.Delete(IO.GetDirectoryName(target.Menu));
        Directory.Delete(target.Home);
        Directory.Delete(root);
        return 0;
    }
}

static class Program
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    static bool Dark()
    {
        if (SystemParameters.HighContrast)
            return SystemColors.WindowColor.R < 128;
        try
        {
            return Object.Equals(
                Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1),
                0);
        }
        catch
        {
            return false;
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 0 && args[0] == "--test")
        {
            try
            {
                return SelfTest.Run();
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
        if (args.Length > 1 || (args.Length == 1 && args[0] != "--uninstall"))
            return 2;
        try
        {
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch (EntryPointNotFoundException)
            {
                SetProcessDPIAware();
            }
            bool remove = args.Length == 1 || Installer.Self.GetManifestResourceInfo("MistSnap.exe") == null;
            Application app = new Application();
            return app.Run(new SetupWindow(Locations.ForCurrentUser(), remove, Dark()));
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("安装程序未能启动。" + error.Message);
            return 1;
        }
    }
}
}
