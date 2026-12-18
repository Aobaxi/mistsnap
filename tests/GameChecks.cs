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
        static void CheckGameMode()
        {
            var check = new GameWatch();
            check.Remember(@"E:\Local\Demo\Game.exe");
            Require(check.Matches(@"E:\Local\Demo\game.exe", "") && !check.Matches(@"C:\test\Game.exe", ""),
                    "exact game catalog path");
            foreach (var exe in new[] { "cs2.exe", "VALORANT-Win64-Shipping.exe",
                                        "DeltaForceClient-Win64-Shipping.exe",
                                        @"E:\SteamLibrary\steamapps\common\Example\play-Win64-Shipping.exe",
                                        @"D:\WeGameApps\Titles\play.exe", @"C:\XboxGames\Test\abc.exe" })
                Require(check.Matches(exe, ""), "game detection " + exe);
            Require(
                !check.Matches(@"E:\SteamLibrary\steamapps\common\Things\tool.exe", "Widget") &&
                    !check.Matches(@"D:\SteamLibrary\steamapps\common\OBS Studio\bin\obs-browser-page.exe",
                                   "Widget", true) &&
                    check.Matches(@"D:\SteamLibrary\steamapps\common\Test\client.exe", "SDL_app"),
                "library tools and windowed games");
            Require(check.Matches(@"E:\Example\client.exe", "UnityWndClass") &&
                        check.Matches(@"D:\Test\client.exe", "UnrealWindow"),
                    "windowed games");
            foreach (var exe in new[] { "chrome.exe", "POWERPNT.EXE", "vlc.exe", "steam.exe", "explorer.exe",
                                        "MistSnap.exe",
                                        @"D:\SteamLibrary\steamapps\common\wallpaper_engine\wallpaper64.exe",
                                        @"D:\Riot Games\Riot Client\RiotClientServices.exe",
                                        @"E:\steamapps\common\test\UnityCrashHandler64.exe",
                                        @"C:\Program Files\Epic Games\Launcher\engine\worker.exe" })
                Require(!check.Matches(exe, ""), "avoid non-game " + exe);
            bool occupied = false;
            int claims = 0, drops = 0;
            var keys = new ShortcutState { Claim =
                                               (id, key) =>
                                           {
                                               claims++;
                                               return !occupied;
                                           },
                                           Release =
                                               id =>
                                           {
                                               drops++;
                                               return true;
                                           },
                                           Save = x =>
                                           { throw new Exception("game transition changed preferences"); } };
            keys.Start("v2|6|75|1", true);
            Require(!keys.Live && keys.Gaming && keys.Direct && keys.Name == "Ctrl + Shift + K" &&
                        claims == 0,
                    "cold start inside game");
            Require(!keys.Choose(StandardKey, false) && claims == 0, "no registration from settings");
            keys.SetGaming(false);
            Require(keys.Accepts(91, 0x4b0006) && keys.Direct, "restore custom");
            keys.SetGaming(true);
            keys.SetGaming(true);
            Require(claims == 1 && drops == 1 && !keys.Live && !keys.Accepts(91, 0x4b0006),
                    "disable queued hotkey");
            var exitEditor = keys.PauseForEditor();
            keys.SetGaming(false);
            Require(!keys.Live, "wait for editor");
            exitEditor();
            Require(keys.Live && claims == 2, "resume once");
            exitEditor = keys.PauseForEditor();
            keys.SetGaming(true);
            exitEditor();
            Require(!keys.Live, "wait for game");
            occupied = true;
            keys.SetGaming(false);
            Require(!keys.Live && keys.Waiting && keys.Direct, "no silent fallback");
            occupied = false;
            Require(keys.TryResume() && keys.Name == "Ctrl + Shift + K" && keys.Direct,
                    "recover after conflict");
            keys.Release = id => false;
            keys.SetGaming(true);
            Require(keys.Live && keys.Releasing && !keys.Accepts(91, 0x4b0006),
                    "failed release blocks dispatch");
            keys.Release = id => true;
            keys.SetGaming(true);
            Require(!keys.Live && !keys.Releasing, "retry release");
            keys.Stop();
            if (SystemTests)
            {
                // Isolated thread registration verifies that Windows can give the key to
                // another client while game mode is active. Never send any real keystrokes.
                var native = new ShortcutState { Claim = (id, key) => RegisterHotKey(
                                                     IntPtr.Zero, id, key.Mods | 0x4000u, key.Vk),
                                                 Release = id => UnregisterHotKey(IntPtr.Zero, id) };
                bool second = false;
                try
                {
                    native.Start("v2|7|135|0", true);
                    native.SetGaming(false);
                    Require(native.Live, "claim test binding");
                    native.SetGaming(true);
                    second = RegisterHotKey(IntPtr.Zero, 243, 0x4007u, 135);
                    Require(second, "key genuinely released");
                    native.SetGaming(false);
                    Require(native.Waiting && !native.Live, "native retry pending");
                    UnregisterHotKey(IntPtr.Zero, 243);
                    second = false;
                    Require(native.TryResume() && native.Accepts(91, 0x870007), "native restore");
                }
                finally
                {
                    if (second)
                        UnregisterHotKey(IntPtr.Zero, 243);
                    native.Stop();
                }
                var watcher = new Mist();
                try
                {
                    watcher.StartWatchingGames();
                    Require(watcher.games.SnapshotValid || watcher.games.Running, "session enumeration");
                    Require(watcher.focusHook != IntPtr.Zero, "focus notifications");
                }
                finally
                {
                    watcher.StopWatchingGames();
                }
            }
            var sample = new Mist();
            sample.shortcut.Start("v2|6|75|0", true);
            var page = sample.ShortcutPage(new Skin(true, true), () =>
                                                                 {});
            Require(!sample.keyEditor.Field.IsEnabled && sample.shortcut.MenuName == "游戏中暂停",
                    "paused indicator");
            var plate = new Canvas { Width = 246, Height = 194, Background = B("#F0F1F3") };
            Put(plate, page, 20, 15);
            Render(plate, 246, 194, "GamePaused");
        }
    }
}
