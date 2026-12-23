using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DeskFocus.Core
{
    public class SteamInfo
    {
        public string SteamInstallPath { get; set; }
        public List<string> LibraryPaths { get; set; }
        public List<string> GameCommonFolders { get; set; }
        public int RunningAppId { get; set; }

        public SteamInfo()
        {
            SteamInstallPath = string.Empty;
            LibraryPaths = new List<string>();
            GameCommonFolders = new List<string>();
            RunningAppId = 0;
        }
    }

    public static class SteamDetector
    {
        private static readonly Regex PathKeyRegex = new Regex(
            "\"path\"\\s+\"([^\"]+)\"",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LegacyNumericPathRegex = new Regex(
            "\"\\d+\"\\s+\"([A-Za-z]:[^\"]+)\"",
            RegexOptions.Compiled);

        public static SteamInfo Detect()
        {
            SteamInfo info = new SteamInfo();
            string steamPath = FindSteamInstallPath();
            info.SteamInstallPath = steamPath ?? string.Empty;
            info.RunningAppId = ReadRunningAppId();

            HashSet<string> libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(steamPath))
            {
                string norm = NormalizePath(steamPath);
                if (!string.IsNullOrEmpty(norm))
                {
                    libs.Add(norm);
                }

                string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdfPath))
                {
                    try
                    {
                        string content = File.ReadAllText(vdfPath);
                        List<string> parsed = ParseLibraryFoldersVdf(content, steamPath);
                        for (int i = 0; i < parsed.Count; i++)
                        {
                            libs.Add(parsed[i]);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            foreach (string lib in libs)
            {
                info.LibraryPaths.Add(lib);
                string commonDir = NormalizeDirPrefix(Path.Combine(lib, "steamapps", "common"));
                if (!string.IsNullOrEmpty(commonDir))
                {
                    info.GameCommonFolders.Add(commonDir);
                }
            }

            return info;
        }

        public static List<string> ParseLibraryFoldersVdf(string vdfContent, string defaultSteamPath)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> result = new List<string>();

            if (!string.IsNullOrEmpty(defaultSteamPath))
            {
                string normDefault = NormalizePath(defaultSteamPath);
                if (!string.IsNullOrEmpty(normDefault) && seen.Add(normDefault))
                {
                    result.Add(normDefault);
                }
            }

            if (string.IsNullOrEmpty(vdfContent))
            {
                return result;
            }

            MatchCollection modernMatches = PathKeyRegex.Matches(vdfContent);
            for (int i = 0; i < modernMatches.Count; i++)
            {
                string raw = modernMatches[i].Groups[1].Value;
                string norm = NormalizePath(raw);
                if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
                {
                    result.Add(norm);
                }
            }

            MatchCollection legacyMatches = LegacyNumericPathRegex.Matches(vdfContent);
            for (int i = 0; i < legacyMatches.Count; i++)
            {
                string raw = legacyMatches[i].Groups[1].Value;
                string norm = NormalizePath(raw);
                if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
                {
                    result.Add(norm);
                }
            }

            return result;
        }

        public static bool IsPathInsideSteamGameLibrary(string exePath, SteamInfo steamInfo)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            string normExe = NormalizePath(exePath);
            if (string.IsNullOrEmpty(normExe)) return false;

            if (normExe.IndexOf("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (steamInfo != null && steamInfo.GameCommonFolders != null)
            {
                for (int i = 0; i < steamInfo.GameCommonFolders.Count; i++)
                {
                    string prefix = steamInfo.GameCommonFolders[i];
                    if (normExe.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string FindSteamInstallPath()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SteamPath");
                        if (val != null)
                        {
                            string p = NormalizePath(val.ToString());
                            if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return p;
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("InstallPath");
                        if (val != null)
                        {
                            string p = NormalizePath(val.ToString());
                            if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return p;
                        }
                    }
                }
            }
            catch
            {
            }

            string[] fallbacks = new string[]
            {
                @"C:\Program Files (x86)\Steam",
                @"C:\Program Files\Steam",
                @"D:\Steam",
                @"E:\Steam"
            };
            for (int i = 0; i < fallbacks.Length; i++)
            {
                if (Directory.Exists(fallbacks[i]))
                {
                    return fallbacks[i];
                }
            }

            return string.Empty;
        }

        private static int ReadRunningAppId()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("RunningAppID");
                        if (val != null)
                        {
                            return Convert.ToInt32(val);
                        }
                    }
                }
            }
            catch
            {
            }
            return 0;
        }

        public static string NormalizePath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;
            string cleaned = rawPath.Trim().Replace("\\\\", "\\").Replace("/", "\\");
            while (cleaned.Contains("\\\\"))
            {
                cleaned = cleaned.Replace("\\\\", "\\");
            }
            return cleaned.TrimEnd('\\');
        }

        private static string NormalizeDirPrefix(string dirPath)
        {
            string norm = NormalizePath(dirPath);
            if (string.IsNullOrEmpty(norm)) return string.Empty;
            return norm + "\\";
        }
    }
}
