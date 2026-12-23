using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DeskFocus.Core
{
    public class ProcessNode
    {
        public int Pid { get; set; }
        public int ParentPid { get; set; }
        public string Name { get; set; }
        public string ExePath { get; set; }
        public bool AccessDenied { get; set; }
    }

    public class MatchResult
    {
        public bool Matched { get; set; }
        public string Tag { get; set; }
        public bool IsPlatformClient { get; set; }
        public bool IsGameProcess { get; set; }

        public MatchResult()
        {
            Tag = string.Empty;
        }
    }

    public static class ProcessDetector
    {
        private static readonly HashSet<string> SteamCoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "steam", "steamwebhelper", "steamservice", "gameoverlayui", "steamerrorreporter", "steamcmd"
        };

        private static readonly HashSet<string> EpicCoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "epicgameslauncher", "epicwebhelper", "eosoverlayrenderer-win64-shipping", "eosoverlayrenderer-win32-shipping"
        };

        private static readonly HashSet<string> WeGameCoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wegame", "tgp_daemon", "rail", "wegamebrowser", "tgp_browser",
            "leagueclient", "leagueclientux", "leagueclientuxrender", "league of legends",
            "crossfire", "dnf", "client", "tenio_dld"
        };

        private static readonly HashSet<string> BattleNetCoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "battle.net", "battle.net helper", "agent",
            "overwatch", "wow", "wowclassic", "hearthstone", "diablo iv", "diablo iii", "diablo iii64", "d2r", "sc2", "sc2_x64", "heroesofthestorm_x64"
        };

        private static readonly HashSet<string> HoyoverseCoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "hyp", "hyphelper", "yuanshen", "genshinimpact", "starrail", "zenlesszonezero", "bh3"
        };

        private static readonly HashSet<string> RiotCoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "riotclientservices", "riotclientux", "riotclientuxrender", "riotclientcrashhandler",
            "valorant", "valorant-win64-shipping", "leagueclient", "leagueclientux", "league of legends"
        };

        private static readonly HashSet<string> SafeDescendantExclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "iexplore", "360se", "360chrome", "qqbrowser",
            "code", "devenv", "rider64", "idea64", "pycharm64", "notepad", "notepad++",
            "cmd", "powershell", "pwsh", "windowsterminal", "conhost", "openconsole",
            "winword", "excel", "powerpnt", "wps", "et", "wpp", "onenote", "outlook",
            "wechat", "weixin", "dingtalk", "feishu", "lark", "teams", "ms-teams", "slack", "zoom", "wemeetapp",
            "taskmgr", "mmc", "regedit", "control", "systemsettings", "applicationframehost", "deskfocus"
        };

        private static readonly HashSet<string> IgnoredWindowClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
            "Windows.UI.Core.CoreWindow", "IME", "MSCTFIME UI", "CicMarshalWndClass",
            "tooltips_class32", "EdgeUiInputTopWndClass", "NativeHWNDHost",
            "UAC_InputIndicatorOverlayWnd", "UAC Input Indicator",
            "CiceroUIWndFrame", "CicLoaderWndClass", "Touch Tooltip Window"
        };

        public static Dictionary<int, ProcessNode> BuildProcessSnapshot()
        {
            Dictionary<int, ProcessNode> map = new Dictionary<int, ProcessNode>();
            IntPtr snap = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1))
            {
                return map;
            }

            try
            {
                NativeMethods.PROCESSENTRY32 pe = new NativeMethods.PROCESSENTRY32();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(NativeMethods.PROCESSENTRY32));

                if (NativeMethods.Process32First(snap, ref pe))
                {
                    do
                    {
                        int pid = (int)pe.th32ProcessID;
                        string rawName = pe.szExeFile ?? string.Empty;
                        string nameNoExt = Path.GetFileNameWithoutExtension(rawName);
                        ProcessNode node = new ProcessNode
                        {
                            Pid = pid,
                            ParentPid = (int)pe.th32ParentProcessID,
                            Name = nameNoExt,
                            ExePath = string.Empty,
                            AccessDenied = false
                        };

                        if (pid > 4)
                        {
                            bool accessDenied;
                            node.ExePath = TryGetProcessExePath(pid, out accessDenied);
                            node.AccessDenied = accessDenied;
                        }

                        map[pid] = node;
                    }
                    while (NativeMethods.Process32Next(snap, ref pe));
                }
            }
            finally
            {
                NativeMethods.CloseHandle(snap);
            }

            return map;
        }

        private static string TryGetProcessExePath(int pid, out bool accessDenied)
        {
            accessDenied = false;
            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (hProc == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 5) accessDenied = true;
                return string.Empty;
            }

            try
            {
                StringBuilder sb = new StringBuilder(1024);
                uint capacity = (uint)sb.Capacity;
                if (NativeMethods.QueryFullProcessImageName(hProc, 0, sb, ref capacity))
                {
                    return sb.ToString();
                }
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
            return string.Empty;
        }

        public static bool IsDescendantOfProcessNames(int pid, Dictionary<int, ProcessNode> snapshot, HashSet<string> ancestorNames)
        {
            if (snapshot == null || ancestorNames == null) return false;
            ProcessNode current;
            if (!snapshot.TryGetValue(pid, out current)) return false;

            if (SafeDescendantExclusions.Contains(current.Name)) return false;

            HashSet<int> visited = new HashSet<int>();
            visited.Add(pid);

            int parentPid = current.ParentPid;
            int depth = 0;
            while (parentPid > 4 && depth < 12 && visited.Add(parentPid))
            {
                ProcessNode parent;
                if (!snapshot.TryGetValue(parentPid, out parent)) break;
                if (ancestorNames.Contains(parent.Name)) return true;
                parentPid = parent.ParentPid;
                depth++;
            }

            return false;
        }

        public static HashSet<int> CollectDescendantPids(IEnumerable<int> rootPids, Dictionary<int, ProcessNode> snapshot)
        {
            HashSet<int> result = new HashSet<int>();
            if (rootPids == null || snapshot == null) return result;

            HashSet<int> roots = new HashSet<int>(rootPids);
            foreach (int r in roots) result.Add(r);

            foreach (KeyValuePair<int, ProcessNode> kvp in snapshot)
            {
                ProcessNode node = kvp.Value;
                if (SafeDescendantExclusions.Contains(node.Name)) continue;

                HashSet<int> visited = new HashSet<int>();
                visited.Add(node.Pid);
                int parentPid = node.ParentPid;
                int depth = 0;
                while (parentPid > 4 && depth < 10 && visited.Add(parentPid))
                {
                    if (roots.Contains(parentPid))
                    {
                        result.Add(node.Pid);
                        break;
                    }
                    ProcessNode parent;
                    if (!snapshot.TryGetValue(parentPid, out parent)) break;
                    parentPid = parent.ParentPid;
                    depth++;
                }
            }

            return result;
        }

        public static MatchResult ClassifyProcess(
            ProcessNode node,
            string windowTitle,
            AppConfig config,
            SteamInfo steamInfo,
            Dictionary<int, ProcessNode> snapshot)
        {
            MatchResult res = new MatchResult();
            if (node == null || config == null) return res;

            string procName = node.Name ?? string.Empty;
            string exePath = node.ExePath ?? string.Empty;
            string title = windowTitle ?? string.Empty;

            // 1. Steam preset
            if (config.EnableSteamPreset)
            {
                if (SteamCoreNames.Contains(procName))
                {
                    res.Matched = true;
                    res.Tag = "Steam";
                    res.IsPlatformClient = true;
                    return res;
                }

                if (SteamDetector.IsPathInsideSteamGameLibrary(exePath, steamInfo))
                {
                    res.Matched = true;
                    res.Tag = "Steam游戏";
                    res.IsGameProcess = true;
                    return res;
                }

                if (IsDescendantOfProcessNames(node.Pid, snapshot, SteamCoreNames))
                {
                    res.Matched = true;
                    res.Tag = "Steam游戏";
                    res.IsGameProcess = true;
                    return res;
                }
            }

            // 2. Epic preset
            if (config.EnableEpicPreset)
            {
                if (EpicCoreNames.Contains(procName))
                {
                    res.Matched = true;
                    res.Tag = "Epic";
                    res.IsPlatformClient = true;
                    return res;
                }
                if (exePath.IndexOf("\\Epic Games\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    IsDescendantOfProcessNames(node.Pid, snapshot, EpicCoreNames))
                {
                    res.Matched = true;
                    res.Tag = "Epic游戏";
                    res.IsGameProcess = true;
                    return res;
                }
            }

            // 3. WeGame preset
            if (config.EnableWeGamePreset)
            {
                if (WeGameCoreNames.Contains(procName))
                {
                    bool isClient = procName.Equals("wegame", StringComparison.OrdinalIgnoreCase) ||
                                    procName.Equals("tgp_daemon", StringComparison.OrdinalIgnoreCase) ||
                                    procName.Equals("rail", StringComparison.OrdinalIgnoreCase) ||
                                    procName.Equals("wegamebrowser", StringComparison.OrdinalIgnoreCase);
                    res.Matched = true;
                    res.Tag = isClient ? "WeGame" : "腾讯游戏";
                    res.IsPlatformClient = isClient;
                    res.IsGameProcess = !isClient;
                    return res;
                }
                if (exePath.IndexOf("\\WeGameApps\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    IsDescendantOfProcessNames(node.Pid, snapshot, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "wegame", "rail" }))
                {
                    res.Matched = true;
                    res.Tag = "WeGame游戏";
                    res.IsGameProcess = true;
                    return res;
                }
            }

            // 4. Battle.net preset
            if (config.EnableBattleNetPreset)
            {
                if (BattleNetCoreNames.Contains(procName))
                {
                    bool isClient = procName.Equals("battle.net", StringComparison.OrdinalIgnoreCase) ||
                                    procName.Equals("battle.net helper", StringComparison.OrdinalIgnoreCase) ||
                                    procName.Equals("agent", StringComparison.OrdinalIgnoreCase);
                    res.Matched = true;
                    res.Tag = isClient ? "战网" : "暴雪游戏";
                    res.IsPlatformClient = isClient;
                    res.IsGameProcess = !isClient;
                    return res;
                }
            }

            // 5. HoYoverse preset
            if (config.EnableHoyoversePreset)
            {
                if (HoyoverseCoreNames.Contains(procName))
                {
                    bool isClient = procName.Equals("hyp", StringComparison.OrdinalIgnoreCase) ||
                                    procName.Equals("hyphelper", StringComparison.OrdinalIgnoreCase);
                    res.Matched = true;
                    res.Tag = isClient ? "米哈游启动器" : "米哈游游戏";
                    res.IsPlatformClient = isClient;
                    res.IsGameProcess = !isClient;
                    return res;
                }
            }

            // 6. Riot preset
            if (config.EnableRiotPreset)
            {
                if (RiotCoreNames.Contains(procName))
                {
                    bool isClient = procName.StartsWith("riotclient", StringComparison.OrdinalIgnoreCase);
                    res.Matched = true;
                    res.Tag = isClient ? "Riot" : "拳头游戏";
                    res.IsPlatformClient = isClient;
                    res.IsGameProcess = !isClient;
                    return res;
                }
            }

            // 7. Custom process name rules
            if (config.CustomProcessRules != null)
            {
                for (int i = 0; i < config.CustomProcessRules.Count; i++)
                {
                    string rule = config.CustomProcessRules[i];
                    if (MatchesProcessRule(procName, rule))
                    {
                        res.Matched = true;
                        res.Tag = "自定义规则";
                        res.IsGameProcess = true;
                        return res;
                    }
                }
            }

            // 8. Custom window title keywords
            if (config.CustomTitleKeywords != null && !string.IsNullOrEmpty(title))
            {
                for (int i = 0; i < config.CustomTitleKeywords.Count; i++)
                {
                    string kw = config.CustomTitleKeywords[i];
                    if (!string.IsNullOrWhiteSpace(kw) &&
                        title.IndexOf(kw.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        res.Matched = true;
                        res.Tag = "标题规则";
                        res.IsGameProcess = true;
                        return res;
                    }
                }
            }

            return res;
        }

        public static bool MatchesProcessRule(string processName, string rule)
        {
            if (string.IsNullOrWhiteSpace(processName) || string.IsNullOrWhiteSpace(rule)) return false;

            string normProc = NormalizeProcessRuleName(processName);
            string normRule = NormalizeProcessRuleName(rule);
            if (string.IsNullOrEmpty(normRule)) return false;

            if (normRule.Contains("*") || normRule.Contains("?"))
            {
                string pattern = "^" + Regex.Escape(normRule).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                return Regex.IsMatch(normProc, pattern, RegexOptions.IgnoreCase);
            }

            return normProc.Equals(normRule, StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizeProcessRuleName(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            string trimmed = input.Trim();
            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 4);
            }
            return trimmed;
        }

        public static List<WindowItem> EnumerateApplicationWindows(
            AppConfig config,
            SteamInfo steamInfo,
            HashSet<int> manualPids,
            HashSet<long> manualHwnds,
            HashSet<long> excludedHwnds,
            out Dictionary<int, ProcessNode> snapshot)
        {
            snapshot = BuildProcessSnapshot();
            List<WindowItem> items = new List<WindowItem>();
            int ownPid = Process.GetCurrentProcess().Id;
            IntPtr shellHwnd = NativeMethods.GetShellWindow();
            bool selfIsAdmin = NativeMethods.IsRunAsAdministrator();

            Dictionary<int, ProcessNode> localSnap = snapshot;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (hWnd == shellHwnd) return true;
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                if (NativeMethods.IsWindowCloaked(hWnd)) return true;

                uint pidUint;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pidUint);
                int pid = (int)pidUint;
                if (pid <= 4 || pid == ownPid) return true;

                string cls = NativeMethods.GetWindowClassName(hWnd);
                if (IgnoredWindowClasses.Contains(cls)) return true;

                string title = NativeMethods.GetWindowTitle(hWnd);
                long exStyle = NativeMethods.GetWindowLongSafe(hWnd, NativeMethods.GWL_EXSTYLE);
                bool isToolWindow = ((uint)exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                bool isAppWindow = ((uint)exStyle & NativeMethods.WS_EX_APPWINDOW) != 0;

                NativeMethods.RECT rect;
                if (!NativeMethods.GetWindowRect(hWnd, out rect)) return true;
                bool isMinimized = NativeMethods.IsIconic(hWnd);
                if (!isMinimized && (rect.Width < 30 || rect.Height < 20)) return true;

                ProcessNode node;
                if (!localSnap.TryGetValue(pid, out node))
                {
                    node = new ProcessNode { Pid = pid, Name = "PID_" + pid, ExePath = string.Empty };
                }

                // Skip empty-title tool/background windows unless it's a Steam window or an app window
                bool isSteamProc = SteamCoreNames.Contains(node.Name);
                if (string.IsNullOrWhiteSpace(title))
                {
                    return true;
                }
                if (isToolWindow && !isAppWindow && !isSteamProc)
                {
                    return true;
                }

                MatchResult match = ClassifyProcess(node, title, config, steamInfo, localSnap);
                bool isExcluded = excludedHwnds != null && excludedHwnds.Contains(hWnd.ToInt64());
                bool manuallySelected = !isExcluded &&
                                        ((manualHwnds != null && manualHwnds.Contains(hWnd.ToInt64())) ||
                                         (manualPids != null && manualPids.Contains(pid)));

                bool effectiveMatched = match.Matched && !isExcluded;
                string tag = isExcluded ? "已排除" : (effectiveMatched ? match.Tag : (manuallySelected ? "手动勾选" : string.Empty));

                WindowItem item = new WindowItem
                {
                    Hwnd = hWnd.ToInt64(),
                    Pid = pid,
                    ProcessName = node.Name,
                    ExePath = node.ExePath,
                    Title = title,
                    MatchTag = tag,
                    IsMatchedByRule = effectiveMatched,
                    IsManuallySelected = manuallySelected,
                    IsPlatformClient = match.IsPlatformClient,
                    IsGameProcess = match.IsGameProcess || (!match.IsPlatformClient && manuallySelected),
                    IsElevatedLikely = !selfIsAdmin && node.AccessDenied
                };
                items.Add(item);
                return true;
            }, IntPtr.Zero);

            // Sort: targeted windows first, then alphabetically by title
            items.Sort(delegate(WindowItem a, WindowItem b)
            {
                if (a.IsTarget != b.IsTarget) return a.IsTarget ? -1 : 1;
                if (a.IsGameProcess != b.IsGameProcess) return a.IsGameProcess ? -1 : 1;
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });

            return items;
        }

        public static bool IsIgnoredSystemWindowClass(string className)
        {
            return IgnoredWindowClasses.Contains(className ?? string.Empty);
        }

        public static bool IsSafeExclusionProcess(string processName)
        {
            return SafeDescendantExclusions.Contains(processName ?? string.Empty);
        }
    }
}
