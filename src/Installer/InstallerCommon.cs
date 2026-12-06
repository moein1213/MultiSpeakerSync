using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace MultiSpeakerSync.Installer
{
    internal static class InstallerConstants
    {
        public const string AppTitle = "Multi-Speaker Sync";
        public const string AppDisplayName = "Multi-Speaker Sync";
        public const string AppVersion = "2.0.0";
        public const string Publisher = "MultiSpeakerSync";
        public const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MultiSpeakerSync";
        public const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunValueName = "MultiSpeakerSync";
        public const string LegacyRunValueName = "AcerMultiSpeakerSync";
        public const string StartMenuFolderName = "Multi-Speaker Sync";
        public const string ShortcutName = "Multi-Speaker Sync.lnk";
        public const string UninstallShortcutName = "Uninstall Multi-Speaker Sync.lnk";
        public const string LegacyUninstallShortcutName = "حذف برنامه (Uninstall).lnk";
        public const string GuideFileName = "USER_GUIDE.txt";
        public const string LegacyGuideFileName = "راهنما_و_تغییرات.txt";
        public const string ExitEventName = @"Local\MultiSpeakerSync_Exit";
        public const string MutexName = @"Local\MultiSpeakerSyncMutex";
    }

    internal static class InstanceStopper
    {
        public static void StopRunningGracefully(string targetDir)
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(InstallerConstants.ExitEventName, out ev))
                {
                    using (ev) { ev.Set(); }
                }
            }
            catch { }

            int selfPid = Process.GetCurrentProcess().Id;
            for (int wait = 0; wait < 30; wait++)
            {
                if (!HasRunningTarget(targetDir, selfPid)) return;
                Thread.Sleep(100);
            }

            try
            {
                Process[] procs = Process.GetProcessesByName("MultiSpeaker");
                for (int i = 0; i < procs.Length; i++)
                {
                    using (Process p = procs[i])
                    {
                        if (p.Id == selfPid) continue;
                        try
                        {
                            p.Kill();
                            p.WaitForExit(1500);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static bool HasRunningTarget(string targetDir, int selfPid)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("MultiSpeaker");
                bool found = false;
                for (int i = 0; i < procs.Length; i++)
                {
                    using (Process p = procs[i])
                    {
                        if (p.Id != selfPid && !p.HasExited) found = true;
                    }
                }
                return found;
            }
            catch { return false; }
        }
    }

    internal static class ShellLinkHelper
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }

        public static void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDir, string description, string iconPath)
        {
            string dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            object linkObj = null;
            try
            {
                linkObj = new ShellLink();
                var link = (IShellLinkW)linkObj;
                link.SetPath(targetPath);
                if (!string.IsNullOrEmpty(arguments)) link.SetArguments(arguments);
                if (!string.IsNullOrEmpty(workingDir)) link.SetWorkingDirectory(workingDir);
                if (!string.IsNullOrEmpty(description)) link.SetDescription(description);
                if (!string.IsNullOrEmpty(iconPath)) link.SetIconLocation(iconPath, 0);

                var file = (IPersistFile)linkObj;
                file.Save(shortcutPath, true);
            }
            finally
            {
                if (linkObj != null) { try { Marshal.ReleaseComObject(linkObj); } catch { } }
            }
        }
    }

    internal static class RegistryCleanup
    {
        public static void CleanAutoStartEntries()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(InstallerConstants.RunRegPath, true))
                {
                    if (k == null) return;
                    k.DeleteValue(InstallerConstants.RunValueName, false);
                    k.DeleteValue(InstallerConstants.LegacyRunValueName, false);
                }
            }
            catch { }
        }
    }
}
