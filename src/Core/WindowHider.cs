using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeskFocus.Core
{
    public class WindowHider
    {
        private readonly StateStore _store;
        private HiddenSessionState _state;

        public bool IsHidden
        {
            get { return _state != null && _state.HasAnythingHidden; }
        }

        public HiddenSessionState CurrentState
        {
            get { return _state; }
        }

        public WindowHider(StateStore store)
        {
            _store = store;
            _state = new HiddenSessionState();
        }

        public int LoadOrphanedStateIfAny()
        {
            HiddenSessionState loaded = _store.LoadHiddenState();
            if (loaded == null || !loaded.HasAnythingHidden)
            {
                _state = new HiddenSessionState();
                return 0;
            }

            // Filter only records whose HWND still exists and matches PID (still hidden)
            List<HiddenWindowRecord> aliveWindows = new List<HiddenWindowRecord>();
            for (int i = 0; i < loaded.Windows.Count; i++)
            {
                HiddenWindowRecord rec = loaded.Windows[i];
                IntPtr hWnd = new IntPtr(rec.Hwnd);
                if (NativeMethods.IsWindow(hWnd))
                {
                    uint pidUint;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pidUint);
                    if ((int)pidUint == rec.Pid && !NativeMethods.IsWindowVisible(hWnd))
                    {
                        aliveWindows.Add(rec);
                    }
                }
            }

            List<int> aliveSuspended = new List<int>();
            for (int i = 0; i < loaded.SuspendedPids.Count; i++)
            {
                if (IsProcessAlive(loaded.SuspendedPids[i]))
                {
                    aliveSuspended.Add(loaded.SuspendedPids[i]);
                }
            }

            loaded.Windows = aliveWindows;
            loaded.SuspendedPids = aliveSuspended;

            if (loaded.Windows.Count == 0 && loaded.SuspendedPids.Count == 0)
            {
                // Clean up stale muted audio if any, then clear file
                if (loaded.MutedAudio.Count > 0)
                {
                    AudioController.RestoreAudio(loaded.MutedAudio);
                }
                _store.ClearHiddenState();
                _state = new HiddenSessionState();
                return 0;
            }

            _state = loaded;
            _store.SaveHiddenState(_state);
            return aliveWindows.Count + aliveSuspended.Count;
        }

        public HideOperationResult HideTargets(
            AppConfig config,
            SteamInfo steamInfo,
            HashSet<int> manualPids,
            HashSet<long> manualHwnds,
            HashSet<long> excludedHwnds,
            bool wasMainFormVisible)
        {
            HideOperationResult result = new HideOperationResult();
            if (IsHidden)
            {
                return result;
            }

            Dictionary<int, ProcessNode> snapshot;
            List<WindowItem> appWindows = ProcessDetector.EnumerateApplicationWindows(
                config, steamInfo, manualPids, manualHwnds, excludedHwnds, out snapshot);

            HashSet<int> targetPids = new HashSet<int>();
            HashSet<int> suspendCandidatePids = new HashSet<int>();
            HashSet<long> explicitTargetHwnds = new HashSet<long>();
            HashSet<int> excludedPids = new HashSet<int>();

            for (int i = 0; i < appWindows.Count; i++)
            {
                WindowItem item = appWindows[i];
                if (excludedHwnds != null && excludedHwnds.Contains(item.Hwnd))
                {
                    excludedPids.Add(item.Pid);
                    continue;
                }
                if (!item.IsTarget) continue;

                explicitTargetHwnds.Add(item.Hwnd);
                targetPids.Add(item.Pid);

                // Only suspend non-platform game processes (never suspend Steam/launchers)
                if (item.IsGameProcess && !item.IsPlatformClient)
                {
                    suspendCandidatePids.Add(item.Pid);
                }
            }

            // Also scan processes matched by preset/rules even if their windows are auxiliary/secondary
            foreach (KeyValuePair<int, ProcessNode> kvp in snapshot)
            {
                ProcessNode node = kvp.Value;
                if (node.Pid <= 4) continue;
                if (excludedPids.Contains(node.Pid) && !targetPids.Contains(node.Pid)) continue;

                MatchResult mr = ProcessDetector.ClassifyProcess(node, string.Empty, config, steamInfo, snapshot);
                if (mr.Matched)
                {
                    targetPids.Add(node.Pid);
                    if (mr.IsGameProcess && !mr.IsPlatformClient)
                    {
                        suspendCandidatePids.Add(node.Pid);
                    }
                }
            }

            if (targetPids.Count == 0 && explicitTargetHwnds.Count == 0)
            {
                return result;
            }

            // Enumerate ALL visible top-level windows belonging to targetPids or explicitTargetHwnds
            // (captures Steam Friends, Chat, Overlay, splash dialogs, multiple game windows, etc.)
            IntPtr foregroundHwnd = NativeMethods.GetForegroundWindow();
            IntPtr shellHwnd = NativeMethods.GetShellWindow();
            int ownPid = Process.GetCurrentProcess().Id;

            List<IntPtr> hwndsToHide = new List<IntPtr>();
            HashSet<long> seenHwnds = new HashSet<long>();

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (hWnd == shellHwnd) return true;
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                if (NativeMethods.IsWindowCloaked(hWnd)) return true;

                uint pidUint;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pidUint);
                int pid = (int)pidUint;
                if (pid <= 4 || pid == ownPid) return true;

                long key = hWnd.ToInt64();
                if (excludedHwnds != null && excludedHwnds.Contains(key)) return true;
                if (!targetPids.Contains(pid) && !explicitTargetHwnds.Contains(key)) return true;

                string cls = NativeMethods.GetWindowClassName(hWnd);
                if (ProcessDetector.IsIgnoredSystemWindowClass(cls)) return true;

                bool isExplicit = explicitTargetHwnds.Contains(key);
                bool isMin = NativeMethods.IsIconic(hWnd);
                NativeMethods.RECT rect;
                bool hasRect = NativeMethods.GetWindowRect(hWnd, out rect);
                if (!isMin && hasRect && (rect.Width <= 0 || rect.Height <= 0)) return true;

                if (!isExplicit && !isMin)
                {
                    string winTitle = NativeMethods.GetWindowTitle(hWnd);
                    long exStyle = NativeMethods.GetWindowLongSafe(hWnd, NativeMethods.GWL_EXSTYLE);
                    bool isToolOrNoAct = (((uint)exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) ||
                                         (((uint)exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0);
                    // Skip tiny untitled system/IME helper overlay windows
                    if (string.IsNullOrWhiteSpace(winTitle) && (isToolOrNoAct || !hasRect || rect.Width < 160 || rect.Height < 100))
                    {
                        return true;
                    }
                }

                if (seenHwnds.Add(key))
                {
                    hwndsToHide.Add(hWnd);
                }
                return true;
            }, IntPtr.Zero);

            if (hwndsToHide.Count == 0)
            {
                return result;
            }

            HiddenSessionState newState = new HiddenSessionState();
            newState.HiddenAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            newState.WasMainFormVisible = wasMainFormVisible;

            HashSet<int> actuallyHiddenPids = new HashSet<int>();
            HashSet<string> blockedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < hwndsToHide.Count; i++)
            {
                IntPtr hWnd = hwndsToHide[i];
                uint pidUint;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pidUint);
                int pid = (int)pidUint;

                ProcessNode pNode;
                string procName = snapshot.TryGetValue(pid, out pNode) ? pNode.Name : ("PID_" + pid);
                string title = NativeMethods.GetWindowTitle(hWnd);

                bool wasMax = NativeMethods.IsZoomed(hWnd);
                bool wasMin = NativeMethods.IsIconic(hWnd);
                bool wasFg = (hWnd == foregroundHwnd);
                bool isFs = !wasMin && NativeMethods.IsFullscreenWindow(hWnd);

                NativeMethods.WINDOWPLACEMENT wp = new NativeMethods.WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(NativeMethods.WINDOWPLACEMENT));
                NativeMethods.GetWindowPlacement(hWnd, ref wp);

                // For fullscreen borderless/exclusive windows, minimize first so GPU/DXGI yields display cleanly
                bool didFsMin = false;
                if (isFs)
                {
                    NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOWMINNOACTIVE);
                    didFsMin = true;
                }

                NativeMethods.ShowWindow(hWnd, NativeMethods.SW_HIDE);

                if (NativeMethods.IsWindowVisible(hWnd))
                {
                    // Failed to hide -> almost certainly elevated target (UIPI)
                    string label = string.IsNullOrEmpty(title) ? procName : string.Format("{0} ({1})", title, procName);
                    if (blockedSet.Add(procName))
                    {
                        result.PrivilegeBlockedApps.Add(label);
                    }
                    continue;
                }

                HiddenWindowRecord rec = new HiddenWindowRecord
                {
                    Hwnd = hWnd.ToInt64(),
                    Pid = pid,
                    ProcessName = procName,
                    Title = title,
                    WasMaximized = wasMax,
                    WasMinimized = wasMin,
                    WasForeground = wasFg,
                    WasFullscreenMinimized = didFsMin,
                    PlacementShowCmd = wp.showCmd,
                    PlacementFlags = wp.flags,
                    NormalLeft = wp.rcNormalPosition.Left,
                    NormalTop = wp.rcNormalPosition.Top,
                    NormalRight = wp.rcNormalPosition.Right,
                    NormalBottom = wp.rcNormalPosition.Bottom
                };
                newState.Windows.Add(rec);
                actuallyHiddenPids.Add(pid);
            }

            result.HiddenWindowCount = newState.Windows.Count;
            if (newState.Windows.Count == 0)
            {
                return result;
            }

            // Mute audio for all actually hidden PIDs + their child processes + sibling webhelper audio
            if (config.MuteAudioOnHide)
            {
                HashSet<int> pidsToMute = ProcessDetector.CollectDescendantPids(actuallyHiddenPids, snapshot);
                bool anySteamHidden = false;
                foreach (int hPid in actuallyHiddenPids)
                {
                    ProcessNode pn;
                    if (snapshot.TryGetValue(hPid, out pn) &&
                        (pn.Name.Equals("steam", StringComparison.OrdinalIgnoreCase) ||
                         pn.Name.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase)))
                    {
                        anySteamHidden = true;
                        break;
                    }
                }
                if (anySteamHidden)
                {
                    foreach (KeyValuePair<int, ProcessNode> kvp in snapshot)
                    {
                        if (kvp.Value.Name.Equals("steam", StringComparison.OrdinalIgnoreCase) ||
                            kvp.Value.Name.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase))
                        {
                            pidsToMute.Add(kvp.Key);
                        }
                    }
                }
                List<HiddenAudioRecord> muted = AudioController.MuteProcesses(pidsToMute);
                newState.MutedAudio = muted;
                result.MutedSessionCount = muted.Count;
            }

            // Optional: suspend single-player game processes
            if (config.SuspendGameProcesses)
            {
                foreach (int gPid in suspendCandidatePids)
                {
                    if (!actuallyHiddenPids.Contains(gPid)) continue;
                    if (TrySuspendProcess(gPid))
                    {
                        newState.SuspendedPids.Add(gPid);
                        result.SuspendedProcessCount++;
                    }
                }
            }

            _state = newState;
            _store.SaveHiddenState(_state);

            // Optional: switch focus to a safe remaining visible work window
            if (config.SwitchToWorkWindow)
            {
                string switchedTitle = SwitchToTopSafeWorkWindow(ownPid);
                result.SwitchedToTitle = switchedTitle;
            }

            return result;
        }

        public RestoreOperationResult RestoreAll()
        {
            RestoreOperationResult result = new RestoreOperationResult();
            if (_state == null || !_state.HasAnythingHidden)
            {
                _state = new HiddenSessionState();
                _store.ClearHiddenState();
                return result;
            }

            // 1. Resume suspended processes FIRST so their window loops can process SW_SHOW immediately
            for (int i = 0; i < _state.SuspendedPids.Count; i++)
            {
                if (TryResumeProcess(_state.SuspendedPids[i]))
                {
                    result.ResumedProcessCount++;
                }
            }

            // 2. Restore audio sessions
            if (_state.MutedAudio != null && _state.MutedAudio.Count > 0)
            {
                result.UnmutedSessionCount = AudioController.RestoreAudio(_state.MutedAudio);
            }

            // 3. Restore all hidden windows in reverse or original order, bringing previous foreground to top last
            IntPtr fgToRestore = IntPtr.Zero;
            for (int i = 0; i < _state.Windows.Count; i++)
            {
                HiddenWindowRecord rec = _state.Windows[i];
                IntPtr hWnd = new IntPtr(rec.Hwnd);

                if (!NativeMethods.IsWindow(hWnd))
                {
                    result.SkippedClosedCount++;
                    continue;
                }

                // Verify PID matches to protect against HWND reuse after process exit
                uint currentPid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out currentPid);
                if ((int)currentPid != rec.Pid)
                {
                    result.SkippedClosedCount++;
                    continue;
                }

                if (rec.WasMinimized)
                {
                    NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOWMINNOACTIVE);
                }
                else
                {
                    NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOW);
                    if (rec.WasFullscreenMinimized || NativeMethods.IsIconic(hWnd))
                    {
                        NativeMethods.ShowWindow(hWnd, rec.WasMaximized ? NativeMethods.SW_SHOWMAXIMIZED : NativeMethods.SW_RESTORE);
                    }
                    else if (rec.WasMaximized && !NativeMethods.IsZoomed(hWnd))
                    {
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOWMAXIMIZED);
                    }
                }

                if (rec.WasForeground)
                {
                    fgToRestore = hWnd;
                }

                result.RestoredWindowCount++;
            }

            if (fgToRestore != IntPtr.Zero && NativeMethods.IsWindow(fgToRestore))
            {
                NativeMethods.ForceForegroundWindow(fgToRestore);
            }

            _state = new HiddenSessionState();
            _store.ClearHiddenState();

            return result;
        }

        private static string SwitchToTopSafeWorkWindow(int ownPid)
        {
            IntPtr shellHwnd = NativeMethods.GetShellWindow();
            IntPtr chosen = IntPtr.Zero;
            string chosenTitle = string.Empty;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (hWnd == shellHwnd) return true;
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                if (NativeMethods.IsIconic(hWnd)) return true;
                if (NativeMethods.IsWindowCloaked(hWnd)) return true;

                uint pidUint;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pidUint);
                int pid = (int)pidUint;
                if (pid <= 4 || pid == ownPid) return true;

                string cls = NativeMethods.GetWindowClassName(hWnd);
                if (ProcessDetector.IsIgnoredSystemWindowClass(cls)) return true;

                long exStyle = NativeMethods.GetWindowLongSafe(hWnd, NativeMethods.GWL_EXSTYLE);
                if (((uint)exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;

                string title = NativeMethods.GetWindowTitle(hWnd);
                if (string.IsNullOrWhiteSpace(title)) return true;

                NativeMethods.RECT rect;
                if (!NativeMethods.GetWindowRect(hWnd, out rect)) return true;
                if (rect.Width < 120 || rect.Height < 80) return true;

                chosen = hWnd;
                chosenTitle = title;
                return false; // Stop at the topmost visible non-hidden work window
            }, IntPtr.Zero);

            if (chosen != IntPtr.Zero)
            {
                NativeMethods.ForceForegroundWindow(chosen);
                return chosenTitle;
            }

            return string.Empty;
        }

        private static bool TrySuspendProcess(int pid)
        {
            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_SUSPEND_RESUME, false, (uint)pid);
            if (hProc == IntPtr.Zero) return false;
            try
            {
                return NativeMethods.NtSuspendProcess(hProc) == 0;
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        private static bool TryResumeProcess(int pid)
        {
            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_SUSPEND_RESUME, false, (uint)pid);
            if (hProc == IntPtr.Zero) return false;
            try
            {
                return NativeMethods.NtResumeProcess(hProc) == 0;
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        private static bool IsProcessAlive(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
