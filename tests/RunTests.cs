using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using DeskFocus.Core;

namespace DeskFocus.Tests
{
    internal static class TestRunner
    {
        private static int _passed;
        private static int _failed;

        private static void Assert(bool cond, string name)
        {
            if (cond)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name);
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            string dummyExe = (args != null && args.Length > 0) ? args[0] : string.Empty;

            TestSteamVdfParsing();
            TestProcessClassificationAndTree();
            TestHotkeyFormattingAndRegistration();
            TestStateStorePersistence();
            if (!string.IsNullOrEmpty(dummyExe) && File.Exists(dummyExe))
            {
                TestLiveHideRestoreAndCrashRecovery(dummyExe);
            }
            else
            {
                Assert(false, "DummyWindow.exe path provided for live integration test");
            }

            Console.WriteLine(string.Format("\nSummary: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void TestSteamVdfParsing()
        {
            string sampleVdf =
                "\"libraryfolders\"\n" +
                "{\n" +
                "    \"0\"\n" +
                "    {\n" +
                "        \"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n" +
                "    }\n" +
                "    \"1\"\n" +
                "    {\n" +
                "        \"path\"\t\t\"D:\\\\SteamLibrary\"\n" +
                "    }\n" +
                "    \"2\"\t\t\"E:\\\\Games\\\\SteamLib\"\n" +
                "}\n";

            List<string> libs = SteamDetector.ParseLibraryFoldersVdf(sampleVdf, @"C:\Program Files (x86)\Steam");
            Assert(libs.Count == 3, "VDF parses modern + legacy libraries without duplicates (got " + libs.Count + ")");
            Assert(libs.Contains(@"D:\SteamLibrary"), "VDF normalizes D:\\SteamLibrary");
            Assert(libs.Contains(@"E:\Games\SteamLib"), "VDF normalizes legacy numeric key E:\\Games\\SteamLib");

            SteamInfo info = new SteamInfo();
            info.GameCommonFolders.Add(@"D:\SteamLibrary\steamapps\common\");
            Assert(SteamDetector.IsPathInsideSteamGameLibrary(@"D:\SteamLibrary\steamapps\common\BlackMythWukong\b1.exe", info), "Recognizes Steam game inside discovered library");
            Assert(SteamDetector.IsPathInsideSteamGameLibrary(@"F:\Other\steamapps\common\Hades\Hades.exe", info), "Recognizes generic \\steamapps\\common\\ path");
            Assert(!SteamDetector.IsPathInsideSteamGameLibrary(@"C:\Program Files\Microsoft VS Code\Code.exe", info), "Does not misclassify VS Code as Steam game");
        }

        private static void TestProcessClassificationAndTree()
        {
            AppConfig cfg = new AppConfig();
            cfg.EnableSteamPreset = true;
            cfg.EnableHoyoversePreset = false;
            cfg.CustomProcessRules.Add("*Win64-Shipping*");
            cfg.CustomTitleKeywords.Add("斗地主");

            SteamInfo sInfo = new SteamInfo();
            sInfo.GameCommonFolders.Add(@"D:\SteamLibrary\steamapps\common\");

            Dictionary<int, ProcessNode> snap = new Dictionary<int, ProcessNode>();
            snap[100] = new ProcessNode { Pid = 100, ParentPid = 4, Name = "steam", ExePath = @"C:\Program Files (x86)\Steam\steam.exe" };
            snap[101] = new ProcessNode { Pid = 101, ParentPid = 100, Name = "steamwebhelper", ExePath = @"C:\Program Files (x86)\Steam\bin\cef\steamwebhelper.exe" };
            snap[200] = new ProcessNode { Pid = 200, ParentPid = 100, Name = "EldenRingLauncher", ExePath = @"D:\SomeOtherDir\launcher.exe" };
            snap[201] = new ProcessNode { Pid = 201, ParentPid = 200, Name = "eldenring", ExePath = @"D:\SomeOtherDir\eldenring.exe" };
            snap[202] = new ProcessNode { Pid = 202, ParentPid = 101, Name = "msedge", ExePath = @"C:\Program Files\Edge\msedge.exe" };
            snap[300] = new ProcessNode { Pid = 300, ParentPid = 4, Name = "b1-Win64-Shipping", ExePath = @"E:\Games\b1-Win64-Shipping.exe" };
            snap[301] = new ProcessNode { Pid = 301, ParentPid = 4, Name = "YuanShen", ExePath = @"D:\Genshin\YuanShen.exe" };
            snap[302] = new ProcessNode { Pid = 302, ParentPid = 4, Name = "chrome", ExePath = @"C:\Chrome\chrome.exe" };

            MatchResult rSteam = ProcessDetector.ClassifyProcess(snap[100], "Steam", cfg, sInfo, snap);
            Assert(rSteam.Matched && rSteam.Tag == "Steam" && rSteam.IsPlatformClient, "Steam client classified as platform client");

            MatchResult rGrandchild = ProcessDetector.ClassifyProcess(snap[201], "ELDEN RING", cfg, sInfo, snap);
            Assert(rGrandchild.Matched && rGrandchild.Tag == "Steam游戏" && rGrandchild.IsGameProcess, "Steam grandchild game classified as Steam游戏");

            MatchResult rEdge = ProcessDetector.ClassifyProcess(snap[202], "GitHub - Edge", cfg, sInfo, snap);
            Assert(!rEdge.Matched, "Browser launched from Steam is safely excluded from descendant matching");

            MatchResult rWildcard = ProcessDetector.ClassifyProcess(snap[300], "Black Myth", cfg, sInfo, snap);
            Assert(rWildcard.Matched && rWildcard.Tag == "自定义规则", "Custom wildcard rule matches b1-Win64-Shipping");

            MatchResult rHoyoOff = ProcessDetector.ClassifyProcess(snap[301], "原神", cfg, sInfo, snap);
            Assert(!rHoyoOff.Matched, "Disabled HoYoverse preset does not match");

            cfg.EnableHoyoversePreset = true;
            MatchResult rHoyoOn = ProcessDetector.ClassifyProcess(snap[301], "原神", cfg, sInfo, snap);
            Assert(rHoyoOn.Matched && rHoyoOn.Tag == "米哈游游戏", "Enabled HoYoverse preset matches YuanShen");

            MatchResult rTitleKw = ProcessDetector.ClassifyProcess(snap[302], "欢乐斗地主 - Chrome", cfg, sInfo, snap);
            Assert(rTitleKw.Matched && rTitleKw.Tag == "标题规则", "Custom title keyword matches window title");
        }

        private static void TestHotkeyFormattingAndRegistration()
        {
            Assert(HotkeyManager.FormatHotkey(NativeMethods.MOD_ALT, (uint)Keys.Oemtilde) == "Alt + ~", "Formats Alt + ~");
            Assert(HotkeyManager.FormatHotkey(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (uint)Keys.H) == "Ctrl + Alt + H", "Formats Ctrl + Alt + H");
            Assert(HotkeyManager.FormatHotkey(0, (uint)Keys.F9) == "F9", "Formats F9");

            using (HotkeyManager hm = new HotkeyManager())
            {
                bool reg = hm.Register(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT, (uint)Keys.F11);
                Assert(reg && hm.IsRegistered, "Registers global Win32 hotkey cleanly");
                hm.Unregister();
                Assert(!hm.IsRegistered, "Unregisters global Win32 hotkey cleanly");
            }
        }

        private static void TestStateStorePersistence()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "DeskFocusTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                StateStore store = new StateStore(tempDir);
                AppConfig cfg = new AppConfig();
                cfg.CustomProcessRules.Add("hades");
                cfg.CustomTitleKeywords.Add("斗地主");
                cfg.EnableEpicPreset = true;
                store.SaveConfig(cfg);

                AppConfig loaded = store.LoadConfig();
                Assert(loaded.EnableEpicPreset && loaded.CustomProcessRules.Contains("hades") && loaded.CustomTitleKeywords.Contains("斗地主"),
                    "StateStore persists and reloads AppConfig with UTF-8 Chinese characters");
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void TestLiveHideRestoreAndCrashRecovery(string dummyExe)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "DeskFocusLiveTest_" + Guid.NewGuid().ToString("N"));
            Process pTarget = null;
            Process pExcluded = null;
            Process pMinTarget = null;

            try
            {
                pTarget = Process.Start(dummyExe, "\"DeskFocusTest_SteamGame_Target\"");
                pExcluded = Process.Start(dummyExe, "\"DeskFocusTest_WorkWindow_KeepVisible\"");
                pMinTarget = Process.Start(dummyExe, "\"DeskFocusTest_MinimizedGame\" --min");

                IntPtr hTarget = WaitForMainWindow(pTarget, 5000);
                IntPtr hExcluded = WaitForMainWindow(pExcluded, 5000);
                IntPtr hMin = WaitForMainWindow(pMinTarget, 5000);

                Assert(hTarget != IntPtr.Zero && NativeMethods.IsWindowVisible(hTarget), "Spawned visible target dummy window");
                Assert(hExcluded != IntPtr.Zero && NativeMethods.IsWindowVisible(hExcluded), "Spawned visible work dummy window");
                Assert(hMin != IntPtr.Zero && NativeMethods.IsWindowVisible(hMin) && NativeMethods.IsIconic(hMin), "Spawned minimized dummy window");

                StateStore store = new StateStore(tempDir);
                AppConfig cfg = new AppConfig();
                cfg.EnableSteamPreset = false;
                cfg.CustomTitleKeywords.Add("DeskFocusTest_SteamGame_Target");
                cfg.CustomTitleKeywords.Add("DeskFocusTest_MinimizedGame");
                cfg.MuteAudioOnHide = true;
                cfg.SwitchToWorkWindow = true;

                SteamInfo sInfo = new SteamInfo();
                HashSet<int> manualPids = new HashSet<int>();
                HashSet<long> manualHwnds = new HashSet<long>();
                HashSet<long> excludedHwnds = new HashSet<long>();
                excludedHwnds.Add(hExcluded.ToInt64());

                // Also add process name rule to ensure excludedHwnds overrides rule matching
                cfg.CustomProcessRules.Add("DummyWindow");

                WindowHider hider = new WindowHider(store);
                HideOperationResult hideRes = hider.HideTargets(cfg, sInfo, manualPids, manualHwnds, excludedHwnds, true);

                Assert(hideRes.HiddenWindowCount == 2, "Hid exactly 2 target windows (got " + hideRes.HiddenWindowCount + ")");
                Assert(!NativeMethods.IsWindowVisible(hTarget), "Target game window is now completely hidden (IsWindowVisible=false)");
                Assert(!NativeMethods.IsWindowVisible(hMin), "Minimized game window is now hidden from taskbar (IsWindowVisible=false)");
                Assert(NativeMethods.IsWindowVisible(hExcluded), "Excluded work window stayed visible");
                Assert(File.Exists(Path.Combine(tempDir, "hidden_state.json")), "Crash-recovery state file persisted on disk");

                // Simulate crash: create a brand-new WindowHider instance and recover from disk
                WindowHider crashedRecoveryHider = new WindowHider(store);
                int recovered = crashedRecoveryHider.LoadOrphanedStateIfAny();
                Assert(recovered == 2 && crashedRecoveryHider.IsHidden, "New instance recovered 2 orphaned hidden windows from disk");

                // Restore all via the recovered instance
                RestoreOperationResult restoreRes = crashedRecoveryHider.RestoreAll();
                Assert(restoreRes.RestoredWindowCount == 2, "Restored both hidden windows (got " + restoreRes.RestoredWindowCount + ")");
                Assert(NativeMethods.IsWindowVisible(hTarget), "Target game window is visible again after restore");
                Assert(NativeMethods.IsWindowVisible(hMin) && NativeMethods.IsIconic(hMin), "Minimized game window restored back to minimized state");
                Assert(!File.Exists(Path.Combine(tempDir, "hidden_state.json")), "State file cleaned up after restore");
            }
            finally
            {
                KillQuietly(pTarget);
                KillQuietly(pExcluded);
                KillQuietly(pMinTarget);
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static IntPtr WaitForMainWindow(Process p, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (p == null || p.HasExited) return IntPtr.Zero;
                p.Refresh();
                if (p.MainWindowHandle != IntPtr.Zero && NativeMethods.IsWindowVisible(p.MainWindowHandle))
                {
                    return p.MainWindowHandle;
                }
                Thread.Sleep(60);
            }
            return IntPtr.Zero;
        }

        private static void KillQuietly(Process p)
        {
            if (p == null) return;
            try
            {
                if (!p.HasExited) p.Kill();
                p.Dispose();
            }
            catch
            {
            }
        }
    }
}
