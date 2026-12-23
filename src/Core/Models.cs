using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace DeskFocus.Core
{
    public class AppConfig
    {
        // Hotkey defaults: Alt + ` (Oemtilde / ~ key right below Esc)
        public uint HotkeyModifiers { get; set; }
        public uint HotkeyKey { get; set; }

        // Platform smart presets
        public bool EnableSteamPreset { get; set; }
        public bool EnableEpicPreset { get; set; }
        public bool EnableWeGamePreset { get; set; }
        public bool EnableBattleNetPreset { get; set; }
        public bool EnableHoyoversePreset { get; set; }
        public bool EnableRiotPreset { get; set; }

        // User custom rules
        public List<string> CustomProcessRules { get; set; }
        public List<string> CustomTitleKeywords { get; set; }

        // Behavior options
        public bool MuteAudioOnHide { get; set; }
        public bool SwitchToWorkWindow { get; set; }
        public bool HideSelfWindow { get; set; }
        public bool StealthHideTrayIcon { get; set; }
        public bool DisguiseTrayIcon { get; set; }
        public bool SuspendGameProcesses { get; set; }
        public bool MinimizeToTrayOnClose { get; set; }
        public bool StartWithWindows { get; set; }

        public AppConfig()
        {
            HotkeyModifiers = NativeMethods.MOD_ALT;
            HotkeyKey = (uint)Keys.Oemtilde;

            EnableSteamPreset = true;
            EnableEpicPreset = false;
            EnableWeGamePreset = false;
            EnableBattleNetPreset = false;
            EnableHoyoversePreset = false;
            EnableRiotPreset = false;

            CustomProcessRules = new List<string>();
            CustomTitleKeywords = new List<string>();

            MuteAudioOnHide = true;
            SwitchToWorkWindow = true;
            HideSelfWindow = true;
            StealthHideTrayIcon = false;
            DisguiseTrayIcon = false;
            SuspendGameProcesses = false;
            MinimizeToTrayOnClose = true;
            StartWithWindows = false;
        }
    }

    public class WindowItem
    {
        public long Hwnd { get; set; }
        public int Pid { get; set; }
        public string ProcessName { get; set; }
        public string ExePath { get; set; }
        public string Title { get; set; }
        public string MatchTag { get; set; }
        public bool IsMatchedByRule { get; set; }
        public bool IsManuallySelected { get; set; }
        public bool IsPlatformClient { get; set; }
        public bool IsGameProcess { get; set; }
        public bool IsElevatedLikely { get; set; }

        public bool IsTarget
        {
            get { return IsMatchedByRule || IsManuallySelected; }
        }
    }

    public class HiddenWindowRecord
    {
        public long Hwnd { get; set; }
        public int Pid { get; set; }
        public string ProcessName { get; set; }
        public string Title { get; set; }
        public bool WasMaximized { get; set; }
        public bool WasMinimized { get; set; }
        public bool WasForeground { get; set; }
        public bool WasFullscreenMinimized { get; set; }
        public int PlacementShowCmd { get; set; }
        public int PlacementFlags { get; set; }
        public int NormalLeft { get; set; }
        public int NormalTop { get; set; }
        public int NormalRight { get; set; }
        public int NormalBottom { get; set; }
    }

    public class HiddenAudioRecord
    {
        public int Pid { get; set; }
        public bool WasAlreadyMuted { get; set; }
    }

    public class HiddenSessionState
    {
        public string HiddenAtIso { get; set; }
        public bool WasMainFormVisible { get; set; }
        public List<HiddenWindowRecord> Windows { get; set; }
        public List<HiddenAudioRecord> MutedAudio { get; set; }
        public List<int> SuspendedPids { get; set; }

        public HiddenSessionState()
        {
            HiddenAtIso = string.Empty;
            Windows = new List<HiddenWindowRecord>();
            MutedAudio = new List<HiddenAudioRecord>();
            SuspendedPids = new List<int>();
        }

        public bool HasAnythingHidden
        {
            get
            {
                return (Windows != null && Windows.Count > 0) ||
                       (MutedAudio != null && MutedAudio.Count > 0) ||
                       (SuspendedPids != null && SuspendedPids.Count > 0);
            }
        }
    }

    public class HideOperationResult
    {
        public int HiddenWindowCount { get; set; }
        public int MutedSessionCount { get; set; }
        public int SuspendedProcessCount { get; set; }
        public List<string> PrivilegeBlockedApps { get; set; }
        public string SwitchedToTitle { get; set; }

        public HideOperationResult()
        {
            PrivilegeBlockedApps = new List<string>();
            SwitchedToTitle = string.Empty;
        }
    }

    public class RestoreOperationResult
    {
        public int RestoredWindowCount { get; set; }
        public int SkippedClosedCount { get; set; }
        public int UnmutedSessionCount { get; set; }
        public int ResumedProcessCount { get; set; }
    }
}
