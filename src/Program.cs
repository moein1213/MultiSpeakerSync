using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using MultiSpeakerSync.Domain;
using MultiSpeakerSync.Infrastructure;
using MultiSpeakerSync.UI;

namespace MultiSpeakerSync
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [STAThread]
        public static int Main(string[] args)
        {
            EnableBestDpiAwareness();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Application.ThreadException += (s, e) =>
            {
                AppLog.WriteError("UI ThreadException: " + e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                AppLog.WriteError("UnhandledException: " + e.ExceptionObject);
            };

            if (HasArg(args, "--exit-running"))
            {
                return SingleInstanceIpc.SignalExitExisting() ? 0 : 1;
            }

            using (var ipc = new SingleInstanceIpc())
            {
                if (!ipc.TryAcquirePrimary())
                {
                    SingleInstanceIpc.SignalShowExisting();
                    return 0;
                }

                AutoStartService.HealLegacyAndPath(Application.ExecutablePath);

                bool startMinimized = HasArg(args, "--minimized");
                var settingsStore = new SettingsStore();
                string initLang = GetArgValue(args, "--init-lang=");
                if (!string.IsNullOrEmpty(initLang) && !File.Exists(settingsStore.SettingsPath))
                {
                    AppSettings initial = settingsStore.Load();
                    initial.Language = AppLocalization.NormalizeCode(initLang);
                    settingsStore.Save(initial);
                }

                using (var engine = new AudioMirrorEngine(settingsStore))
                {
                    engine.Start();
                    var form = new MainForm(engine, startMinimized);

                    ipc.ShowRequested += () =>
                    {
                        if (form.IsHandleCreated && !form.IsDisposed)
                        {
                            try { form.BeginInvoke((Action)form.ShowAndFocus); } catch { }
                        }
                    };
                    ipc.ExitRequested += () =>
                    {
                        if (form.IsHandleCreated && !form.IsDisposed)
                        {
                            try { form.BeginInvoke((Action)form.RequestGracefulExit); } catch { }
                        }
                    };

                    SessionEndingEventHandler sessionHandler = (s, e) =>
                    {
                        try { engine.Stop(); } catch { }
                    };
                    SystemEvents.SessionEnding += sessionHandler;

                    try
                    {
                        Application.Run(form);
                    }
                    finally
                    {
                        SystemEvents.SessionEnding -= sessionHandler;
                        engine.Stop();
                    }
                }
            }
            return 0;
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string GetArgValue(string[] args, string prefix)
        {
            if (args == null || string.IsNullOrEmpty(prefix)) return "";
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return a.Substring(prefix.Length).Trim('"');
            }
            return "";
        }

        private static void EnableBestDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (HANDLE)-4 on Windows 10 1703+
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                return;
            }
            catch { }
            try { SetProcessDPIAware(); } catch { }
        }
    }
}
