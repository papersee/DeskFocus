using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace DeskFocus.Core
{
    public class StateStore
    {
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "DeskFocus";

        private readonly string _dataDir;
        private readonly string _configPath;
        private readonly string _statePath;
        private readonly JavaScriptSerializer _serializer;

        public string DataDirectory { get { return _dataDir; } }

        public StateStore(string customDataDir)
        {
            _serializer = new JavaScriptSerializer();
            _serializer.MaxJsonLength = 4 * 1024 * 1024;

            if (!string.IsNullOrWhiteSpace(customDataDir))
            {
                _dataDir = customDataDir;
            }
            else
            {
                _dataDir = ResolveDataDirectory();
            }

            Directory.CreateDirectory(_dataDir);
            _configPath = Path.Combine(_dataDir, "config.json");
            _statePath = Path.Combine(_dataDir, "hidden_state.json");
        }

        private static string ResolveDataDirectory()
        {
            // Prefer portable folder next to exe if writable, otherwise AppData\DeskFocus
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string probe = Path.Combine(exeDir, ".deskfocus_write_test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return exeDir;
            }
            catch
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "DeskFocus");
            }
        }

        public AppConfig LoadConfig()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    string json = File.ReadAllText(_configPath, Encoding.UTF8);
                    AppConfig cfg = _serializer.Deserialize<AppConfig>(json);
                    if (cfg != null)
                    {
                        if (cfg.CustomProcessRules == null) cfg.CustomProcessRules = new System.Collections.Generic.List<string>();
                        if (cfg.CustomTitleKeywords == null) cfg.CustomTitleKeywords = new System.Collections.Generic.List<string>();
                        if (cfg.HotkeyKey == 0)
                        {
                            cfg.HotkeyModifiers = NativeMethods.MOD_ALT;
                            cfg.HotkeyKey = (uint)System.Windows.Forms.Keys.Oemtilde;
                        }
                        return cfg;
                    }
                }
            }
            catch
            {
            }

            return new AppConfig();
        }

        public void SaveConfig(AppConfig config)
        {
            if (config == null) return;
            try
            {
                string json = _serializer.Serialize(config);
                AtomicWrite(_configPath, json);
            }
            catch
            {
            }
        }

        public HiddenSessionState LoadHiddenState()
        {
            try
            {
                if (File.Exists(_statePath))
                {
                    string json = File.ReadAllText(_statePath, Encoding.UTF8);
                    HiddenSessionState state = _serializer.Deserialize<HiddenSessionState>(json);
                    if (state != null)
                    {
                        if (state.Windows == null) state.Windows = new System.Collections.Generic.List<HiddenWindowRecord>();
                        if (state.MutedAudio == null) state.MutedAudio = new System.Collections.Generic.List<HiddenAudioRecord>();
                        if (state.SuspendedPids == null) state.SuspendedPids = new System.Collections.Generic.List<int>();
                        return state;
                    }
                }
            }
            catch
            {
            }

            return new HiddenSessionState();
        }

        public void SaveHiddenState(HiddenSessionState state)
        {
            try
            {
                if (state == null || !state.HasAnythingHidden)
                {
                    ClearHiddenState();
                    return;
                }
                string json = _serializer.Serialize(state);
                AtomicWrite(_statePath, json);
            }
            catch
            {
            }
        }

        public void ClearHiddenState()
        {
            try
            {
                if (File.Exists(_statePath))
                {
                    File.Delete(_statePath);
                }
            }
            catch
            {
            }
        }

        private static void AtomicWrite(string path, string content)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Replace(tmp, path, null);
            }
            else
            {
                File.Move(tmp, path);
            }
        }

        public static bool SetStartWithWindows(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        key.SetValue(RunValueName, string.Format("\"{0}\" --minimized", exePath));
                    }
                    else
                    {
                        if (key.GetValue(RunValueName) != null)
                        {
                            key.DeleteValue(RunValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsStartWithWindowsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
