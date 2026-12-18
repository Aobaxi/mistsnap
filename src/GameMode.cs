using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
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

    // Only inspect game identity. No keyboard hook or in-process game component.
    sealed class GameWatch
    {
        [DllImport("user32")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32")]
        static extern IntPtr OpenProcess(uint rights, bool inherit, uint pid);
        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path,
                                                     ref int size);
        [DllImport("kernel32")]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32")]
        static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entry
        {
            public uint size, usage, pid;
            public UIntPtr heap;
            public uint module, threads, parent;
            public int priority;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string name;
        }
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool Process32FirstW(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool Process32NextW(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32")]
        static extern bool ProcessIdToSessionId(uint pid, out uint session);
        [DllImport("kernel32")]
        static extern uint GetCurrentProcessId();
        static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase;
        static readonly HashSet<string> Games =
            new HashSet<string>(Ci) { "cs2.exe",
                                      "csgo.exe",
                                      "VALORANT.exe",
                                      "VALORANT-Win64-Shipping.exe",
                                      "DeltaForce.exe",
                                      "DeltaForceClient.exe",
                                      "DeltaForceClient-Win64-Shipping.exe",
                                      "DeltaForce-Win64-Shipping.exe",
                                      "League of Legends.exe",
                                      "TslGame.exe",
                                      "GenshinImpact.exe",
                                      "YuanShen.exe",
                                      "StarRail.exe",
                                      "Overwatch.exe",
                                      "r5apex.exe",
                                      "r5apex_dx12.exe",
                                      "FortniteClient-Win64-Shipping.exe",
                                      "RainbowSix.exe",
                                      "NarakaBladepoint.exe",
                                      "dota2.exe" };
        static readonly HashSet<string> Ignore = new HashSet<string>(Ci) { "steam.exe",
                                                                           "steamwebhelper.exe",
                                                                           "GameOverlayUI.exe",
                                                                           "LeagueClient.exe",
                                                                           "LeagueClientUx.exe",
                                                                           "LeagueClientUxRender.exe",
                                                                           "RiotClientServices.exe",
                                                                           "WeGame.exe",
                                                                           "EpicGamesLauncher.exe",
                                                                           "完美世界竞技平台.exe",
                                                                           "UnrealEditor.exe",
                                                                           "Unity.exe",
                                                                           "wallpaper32.exe",
                                                                           "wallpaper64.exe",
                                                                           "wallpaperengine.exe",
                                                                           "LosslessScaling.exe",
                                                                           "obs64.exe",
                                                                           "blender.exe",
                                                                           "Soundpad.exe",
                                                                           "explorer.exe",
                                                                           "msedge.exe",
                                                                           "chrome.exe",
                                                                           "firefox.exe",
                                                                           "POWERPNT.EXE",
                                                                           "wps.exe",
                                                                           "vlc.exe",
                                                                           "mpv.exe",
                                                                           "MistSnap.exe" };
        static readonly string[] Folders = { @"\steamapps\common\", @"\wegameapps\",
                                             @"\xboxgames\",        @"\epic games\",
                                             @"\gog galaxy\games\", @"\ubisoft game launcher\games\",
                                             @"\riot games\",       @"\逆水寒（ngp游戏平台）\" };
        readonly HashSet<string> catalog = new HashSet<string>(Ci);
        readonly HashSet<string> candidates = new HashSet<string>(Ci);
        readonly Dictionary<uint, string> seenGames = new Dictionary<uint, string>();
        readonly uint self = GetCurrentProcessId();
        uint session;
        [DllImport("psapi.dll")]
        static extern bool EnumProcesses([Out] uint[] ids, int bytes, out int copied);
        uint[] previous = new uint[4096], current = new uint[4096];
        int count = -1;
        bool ProcessesChanged()
        {
            int bytes;
            if (!EnumProcesses(current, current.Length * 4, out bytes) || bytes == current.Length * 4)
                return true;
            int n = bytes / 4;
            bool changed = n != count;
            if (!changed)
                for (int i = 0; i < n; i++)
                    if (previous[i] != current[i])
                    {
                        changed = true;
                        break;
                    }
            var old = previous;
            previous = current;
            current = old;
            count = n;
            return changed;
        }
        IntPtr lastWindow;
        uint lastPid;
        public bool Running { get; private set; }
        public bool SnapshotValid { get; private set; }
        public GameWatch()
        {
            ProcessIdToSessionId(self, out session);
            try
            {
                using (var list = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                {
                    if (list != null)
                        foreach (string item in list.GetSubKeyNames())
                        {
                            try
                            {
                                using (var sub = list.OpenSubKey(item))
                                {
                                    if (sub != null)
                                        Remember(sub.GetValue("MatchedExeFullPath") as string);
                                }
                            }
                            catch (Exception)
                            {
                            }
                        }
                }
            }
            catch (Exception)
            {
            }
        }
        public void Remember(string path)
        {
            if (String.IsNullOrEmpty(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return;
            var name = IO.GetFileName(path);
            if (Excluded(name))
                return;
            catalog.Add(path);
            candidates.Add(name);
        }
        static bool Excluded(string name)
        {
            if (String.IsNullOrEmpty(name) || Ignore.Contains(name))
                return true;
            var lower = name.ToLowerInvariant();
            return lower.Contains("launcher") || lower.Contains("crash") || lower.Contains("anticheat") ||
                   lower.Contains("helper") || lower.Contains("updater") || lower.StartsWith("riotclient") ||
                   lower.StartsWith("easyanti") || lower.StartsWith("unrealcef") ||
                   lower.StartsWith("epicweb") || lower.StartsWith("epiconline") ||
                   lower.StartsWith("gamebar");
        }
        public bool Matches(string file, string windowClass, bool full = false)
        {
            string name = IO.GetFileName(file);
            if (Games.Contains(name))
                return true;
            if (Excluded(name))
                return false;
            var path = file.ToLowerInvariant();
            if (path.Contains(@"\wallpaper_engine\") || path.Contains(@"\steamworks shared\") ||
                path.Contains(@"\epic games\launcher\") || path.Contains(@"\riot games\riot client\") ||
                path.Contains(@"\easyanticheat\") || path.Contains(@"\steamvr\"))
                return false;
            if (path.Contains(@"\lossless scaling\") || path.Contains(@"\obs studio\") ||
                path.Contains(@"\soundpad\") || path.Contains(@"\steam controller configs\") ||
                path.Contains(@"\blender\"))
                return false;
            if (catalog.Contains(file))
                return true;
            if (windowClass == "UnityWndClass" || windowClass == "UnrealWindow" || windowClass == "Valve001")
                return true;
            if (path.Contains(@"\steamapps\common\"))
            {
                return full || name.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase) ||
                       windowClass == "GLFW30" || windowClass == "SDL_app" || windowClass == "SDL3_app" ||
                       windowClass == "YYGameMakerYY" || windowClass == "Godot" || windowClass == "LWJGL" ||
                       windowClass == "FNAWindow";
            }
            foreach (var folder in Folders)
                if (path.Contains(folder))
                    return true;
            return false;
        }
        static string PathFor(uint pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero)
                return "";
            try
            {
                int size = 1024;
                var path = new StringBuilder(size);
                return QueryFullProcessImageName(h, 0, path, ref size) ? path.ToString() : "";
            }
            finally
            {
                CloseHandle(h);
            }
        }
        bool Inspect(IntPtr window, uint pid)
        {
            if (pid == 0 || pid == self)
                return false;
            var file = PathFor(pid);
            if (file.Length == 0)
                return false;
            var kind = new StringBuilder(128);
            GetClassName(window, kind, 128);
            bool full = file.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        !IsIconic(window) &&
                        IsFull(window, BoundsOf(window), F.Screen.FromHandle(window).Bounds);
            if (!Matches(file, kind.ToString(), full))
                return false;
            // Invalidate an older idle snapshot even if a short game exits before
            // the next process check and the set of PIDs looks identical again.
            SnapshotValid = false;
            seenGames[pid] = IO.GetFileName(file);
            return true;
        }
        public void DiscoverWindows()
        {
            var checkedIds = new HashSet<uint>();
            EnumWindows(
                (window, arg) =>
                {
                    if (!IsWindowVisible(window))
                        return true;
                    uint pid;
                    GetWindowThreadProcessId(window, out pid);
                    if (checkedIds.Add(pid))
                        Inspect(window, pid);
                    return true;
                },
                IntPtr.Zero);
        }
        bool KnownProcess(Entry e)
        {
            if (e.pid == 0 || e.pid == self)
                return false;
            string name;
            if (seenGames.TryGetValue(e.pid, out name) && Ci.Equals(name, e.name))
                return true;
            if (!Games.Contains(e.name) && !candidates.Contains(e.name))
                return false;
            uint own;
            if (!ProcessIdToSessionId(e.pid, out own) || own != session)
                return false;
            // Protected games may not expose a path. Only use exact known names in that case.
            if (Games.Contains(e.name))
                return true;
            string file = PathFor(e.pid);
            return catalog.Contains(file) && Matches(file, "");
        }
        bool ScanProcesses()
        {
            var handle = CreateToolhelp32Snapshot(2, 0);
            if (handle == new IntPtr(-1))
                return Running;
            try
            {
                var e = new Entry { size = (uint)Marshal.SizeOf(typeof(Entry)) };
                if (!Process32FirstW(handle, ref e))
                    return Running;
                var found = new Dictionary<uint, string>();
                do
                {
                    if (KnownProcess(e))
                        found[e.pid] = e.name;
                } while (Process32NextW(handle, ref e));
                if (Marshal.GetLastWin32Error() != 18)
                    return Running;
                SnapshotValid = true;
                seenGames.Clear();
                foreach (var pair in found)
                    seenGames[pair.Key] = pair.Value;
                return found.Count != 0;
            }
            finally
            {
                CloseHandle(handle);
            }
        }
        public bool Check(bool force = false)
        {
            var focus = GetForegroundWindow();
            uint pid = 0;
            if (focus != IntPtr.Zero)
                GetWindowThreadProcessId(focus, out pid);
            bool changed = focus != lastWindow || pid != lastPid;
            lastWindow = focus;
            lastPid = pid;
            if (pid != 0 && seenGames.ContainsKey(pid) && !changed && !force)
                return Running = true;
            if ((force || changed) && Inspect(focus, pid))
                return Running = true;
            if (!ProcessesChanged() && SnapshotValid)
                return Running;
            SnapshotValid = false;
            return Running = ScanProcesses();
        }
    }

    // Only observe focus transitions, outside the target process.
    delegate void FocusChanged(IntPtr hook, uint kind, IntPtr window, int objectId, int childId, uint thread,
                               uint time);
    [DllImport("user32")]
    static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, FocusChanged fn, uint pid,
                                         uint tid, uint flags);
    [DllImport("user32")]
    static extern bool UnhookWinEvent(IntPtr hook);
    FocusChanged onFocus;
    IntPtr focusHook;
    GameWatch games;
    int retryTicks;
    bool StartWatchingGames()
    {
        games = new GameWatch();
        games.DiscoverWindows();
        onFocus = delegate
        {
            if (games != null && !Dispatcher.HasShutdownStarted)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => RefreshGames(false)));
        };
        focusHook = SetWinEventHook(3, 3, IntPtr.Zero, onFocus, 0, 0, 2);
        return games.Check(true);
    }
    void StopWatchingGames()
    {
        games = null;
        if (focusHook != IntPtr.Zero)
            UnhookWinEvent(focusHook);
        focusHook = IntPtr.Zero;
        onFocus = null;
    }
    bool RefreshGames(bool force)
    {
        if (games == null)
            return shortcut.Gaming;
        bool changed = shortcut.SetGaming(games.Check(force));
        if (shortcut.Waiting && !changed && ++retryTicks >= 5)
        {
            retryTicks = 0;
            changed = shortcut.TryResume();
        }
        if (changed)
        {
            retryTicks = 0;
            ShortcutHint();
            if (keyEditor != null)
                keyEditor.Refresh();
        }
        return shortcut.Gaming;
    }
}
