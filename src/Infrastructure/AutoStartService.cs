using System;
using Microsoft.Win32;

namespace MultiSpeakerSync.Infrastructure
{
    public static class AutoStartService
    {
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string CurrentValueName = "MultiSpeakerSync";
        public const string LegacyValueName = "AcerMultiSpeakerSync";

        public static bool IsEnabled()
        {
            return IsEnabled(RunRegPath);
        }

        public static bool IsEnabled(string runRegPath)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(runRegPath, false))
                {
                    return k != null && k.GetValue(CurrentValueName) != null;
                }
            }
            catch { return false; }
        }

        public static void SetEnabled(bool enable, string executablePath)
        {
            SetEnabled(enable, executablePath, RunRegPath);
        }

        public static void SetEnabled(bool enable, string executablePath, string runRegPath)
        {
            try
            {
                if (enable)
                {
                    if (string.IsNullOrEmpty(executablePath)) return;
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(runRegPath))
                    {
                        if (k == null) return;
                        k.DeleteValue(LegacyValueName, false);
                        k.SetValue(CurrentValueName, "\"" + executablePath + "\" --minimized");
                    }
                }
                else
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(runRegPath, true))
                    {
                        if (k == null) return;
                        k.DeleteValue(LegacyValueName, false);
                        k.DeleteValue(CurrentValueName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.WriteError("AutoStart SetEnabled failed: " + ex.Message);
            }
        }

        // Migrates legacy Acer-specific entry and repairs stale paths if the executable moved.
        public static void HealLegacyAndPath(string currentExePath)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (k == null) return;
                    object legacyVal = k.GetValue(LegacyValueName);
                    object curVal = k.GetValue(CurrentValueName);
                    string desired = "\"" + currentExePath + "\" --minimized";

                    if (legacyVal != null)
                    {
                        k.DeleteValue(LegacyValueName, false);
                        if (curVal == null)
                        {
                            k.SetValue(CurrentValueName, desired);
                            AppLog.Write("Migrated legacy AutoStart entry to " + desired);
                        }
                    }
                    else if (curVal != null)
                    {
                        string existing = curVal as string;
                        if (!string.Equals(existing, desired, StringComparison.OrdinalIgnoreCase))
                        {
                            k.SetValue(CurrentValueName, desired);
                            AppLog.Write("Updated AutoStart path to " + desired);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.WriteError("AutoStart HealLegacyAndPath failed: " + ex.Message);
            }
        }
    }
}
