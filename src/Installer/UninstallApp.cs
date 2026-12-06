using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;
using MultiSpeakerSync.Domain;

namespace MultiSpeakerSync.Installer
{
    internal sealed class UninstallForm : Form
    {
        public bool PurgeUserData { get; private set; }
        private readonly CheckBox _chkPurge;

        public UninstallForm(string installDir)
            : this(installDir, AppLocalization.CurrentLanguage)
        {
        }

        public UninstallForm(string installDir, string langCode)
        {
            string lang = AppLocalization.NormalizeCode(langCode);
            bool isRtl = AppLocalization.IsRtl(lang);

            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Text = AppLocalization.T(lang, "uninst_win_title");
            Size = new Size(520, 275);
            MinimumSize = new Size(480, 255);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            RightToLeft = isRtl ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = isRtl;
            Font = new Font("Tahoma", 9.0f);
            BackColor = Color.FromArgb(248, 250, 252);
            ForeColor = Color.FromArgb(15, 23, 42);

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(18, 14, 18, 16),
                BackColor = Color.FromArgb(248, 250, 252)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var lbl = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = AppLocalization.T(lang, "uninst_prompt"),
                ForeColor = Color.FromArgb(15, 23, 42)
            };

            var lblPath = new Label
            {
                Dock = DockStyle.Fill,
                RightToLeft = RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(15, 23, 42),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(6, 0, 6, 0),
                Text = installDir ?? ""
            };

            _chkPurge = new CheckBox
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Text = AppLocalization.T(lang, "uninst_chk_purge"),
                Checked = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 6, 0, 0)
            };

            var btnRow = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent
            };
            btnRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            var btnUninstall = new Button
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 8, 0),
                Text = AppLocalization.T(lang, "uninst_btn_remove"),
                BackColor = Color.FromArgb(185, 28, 28),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Tahoma", 9.0f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                DialogResult = DialogResult.OK
            };
            btnUninstall.FlatAppearance.BorderSize = 1;
            btnUninstall.FlatAppearance.BorderColor = Color.FromArgb(127, 29, 29);
            btnUninstall.Click += (s, e) => { PurgeUserData = _chkPurge.Checked; };

            var btnCancel = new Button
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(8, 0, 0, 0),
                Text = AppLocalization.T(lang, "uninst_btn_cancel"),
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = Color.FromArgb(15, 23, 42),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                DialogResult = DialogResult.Cancel
            };
            btnCancel.FlatAppearance.BorderSize = 1;
            btnCancel.FlatAppearance.BorderColor = Color.FromArgb(100, 116, 139);

            btnRow.Controls.Add(btnUninstall, 0, 0);
            btnRow.Controls.Add(btnCancel, 1, 0);

            AcceptButton = btnUninstall;
            CancelButton = btnCancel;
            root.Controls.Add(lbl, 0, 0);
            root.Controls.Add(lblPath, 0, 1);
            root.Controls.Add(_chkPurge, 0, 2);
            root.Controls.Add(btnRow, 0, 3);
            Controls.Add(root);
        }
    }

    internal static class UninstallApp
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [STAThread]
        private static int Main(string[] args)
        {
            EnableBestDpiAwareness();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool silent = HasArg(args, "/SILENT") || HasArg(args, "/VERYSILENT");
            bool purge = HasArg(args, "/PURGE");
            string lang = ResolvePreferredLanguage(args);
            AppLocalization.CurrentLanguage = lang;

            string installDir = ResolveInstallDir();
            if (!silent)
            {
                using (var dlg = new UninstallForm(installDir, lang))
                {
                    if (dlg.ShowDialog() != DialogResult.OK) return 1;
                    purge = dlg.PurgeUserData;
                }
            }

            try
            {
                ExecuteUninstall(installDir, purge);
                if (!silent)
                {
                    MessageBox.Show(AppLocalization.T(lang, "uninst_done_msg"), InstallerConstants.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    MessageBox.Show(AppLocalization.F(lang, "uninst_err_fmt", ex.Message), InstallerConstants.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return 1;
            }
        }

        private static void EnableBestDpiAwareness()
        {
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                return;
            }
            catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        private static string ResolveInstallDir()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(InstallerConstants.UninstallRegPath, false))
                {
                    if (k != null)
                    {
                        string loc = k.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc))
                            return Path.GetFullPath(loc);
                    }
                }
            }
            catch { }
            return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
        }

        private static void ExecuteUninstall(string installDir, bool purgeUserData)
        {
            InstanceStopper.StopRunningGracefully(installDir);
            RegistryCleanup.CleanAutoStartEntries();

            try { Registry.CurrentUser.DeleteSubKeyTree(InstallerConstants.UninstallRegPath, false); } catch { }

            string startPrograms = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                InstallerConstants.StartMenuFolderName);
            TryDeleteFile(Path.Combine(startPrograms, InstallerConstants.ShortcutName));
            TryDeleteFile(Path.Combine(startPrograms, InstallerConstants.UninstallShortcutName));
            TryDeleteFile(Path.Combine(startPrograms, InstallerConstants.LegacyUninstallShortcutName));
            try { if (Directory.Exists(startPrograms)) Directory.Delete(startPrograms, false); } catch { }

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            TryDeleteFile(Path.Combine(desktop, InstallerConstants.ShortcutName));

            TryDeleteFile(Path.Combine(installDir, "MultiSpeaker.exe"));
            TryDeleteFile(Path.Combine(installDir, "MultiSpeaker.exe.config"));
            TryDeleteFile(Path.Combine(installDir, InstallerConstants.GuideFileName));
            TryDeleteFile(Path.Combine(installDir, InstallerConstants.LegacyGuideFileName));

            if (purgeUserData)
            {
                string userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiSpeakerSync");
                try { if (Directory.Exists(userData)) Directory.Delete(userData, true); } catch { }
            }

            // Self-delete Uninstall.exe and empty install folder (non-recursive rmdir never deletes unrelated files).
            string selfExe = Application.ExecutablePath;
            string selfDir = Path.GetDirectoryName(selfExe);
            string cmdArgs = string.Format("/c ping -n 3 127.0.0.1 >nul & del /f /q \"{0}\" & rmdir \"{1}\"", selfExe, installDir);
            if (!string.Equals(selfDir, installDir, StringComparison.OrdinalIgnoreCase))
                cmdArgs = string.Format("/c ping -n 3 127.0.0.1 >nul & del /f /q \"{0}\" & rmdir \"{1}\" & rmdir \"{2}\"", selfExe, selfDir, installDir);

            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", cmdArgs)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch { }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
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

        private static string ResolvePreferredLanguage(string[] args)
        {
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (a.StartsWith("/LANG=", StringComparison.OrdinalIgnoreCase))
                        return AppLocalization.NormalizeCode(a.Substring(6).Trim('"'));
                }
            }
            try
            {
                string cfgPath = Path.Combine(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiSpeakerSync"),
                    "settings.json");
                if (File.Exists(cfgPath))
                {
                    string txt = File.ReadAllText(cfgPath);
                    Match m = Regex.Match(txt, "\"Language\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (m.Success)
                        return AppLocalization.NormalizeCode(m.Groups[1].Value);
                }
            }
            catch { }
            return AppLocalization.DefaultLanguage;
        }
    }
}
