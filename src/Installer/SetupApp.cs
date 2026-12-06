using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using MultiSpeakerSync.Domain;

namespace MultiSpeakerSync.Installer
{
    internal sealed class InstallOptions
    {
        public string TargetDir;
        public bool CreateDesktopShortcut;
        public bool CreateStartMenuShortcut;
        public bool EnableAutoStart;
        public bool LaunchAfterInstall;
        public bool Silent;
        public string Language;
    }

    internal static class PayloadExtractor
    {
        public const string ResourceName = "MultiSpeakerSetup.payload.gz";

        public static void ExtractVerified(string targetDir, string langCode, Action<int, string> progress)
        {
            string lang = AppLocalization.NormalizeCode(langCode);
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream resStream = asm.GetManifestResourceStream(ResourceName))
            {
                if (resStream == null)
                    throw new InvalidOperationException("Embedded setup payload not found.");

                using (var gz = new GZipStream(resStream, CompressionMode.Decompress))
                using (var br = new BinaryReader(gz, Encoding.UTF8))
                {
                    int fileCount = br.ReadInt32();
                    if (fileCount <= 0 || fileCount > 64)
                        throw new InvalidDataException("Invalid payload entry count.");

                    string fullRoot = Path.GetFullPath(targetDir).TrimEnd('\\', '/') + "\\";
                    for (int i = 0; i < fileCount; i++)
                    {
                        string relName = br.ReadString();
                        string expectedSha = br.ReadString();
                        int len = br.ReadInt32();
                        if (len < 0 || len > 100 * 1024 * 1024)
                            throw new InvalidDataException("Invalid payload entry length.");

                        byte[] data = br.ReadBytes(len);
                        if (data.Length != len)
                            throw new EndOfStreamException("Incomplete payload entry data.");

                        using (var sha = SHA256.Create())
                        {
                            string actualSha = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
                            if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("SHA-256 verification failed: " + relName);
                        }

                        string safeRel = (relName ?? "").Replace('/', '\\').TrimStart('\\');
                        if (string.IsNullOrEmpty(safeRel) || safeRel.Contains("..") || Path.IsPathRooted(safeRel))
                            throw new UnauthorizedAccessException("Unsafe path in setup payload: " + relName);

                        string destPath = Path.GetFullPath(Path.Combine(targetDir, safeRel));
                        if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                            throw new UnauthorizedAccessException("Unsafe target path in setup payload: " + relName);

                        string parent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                            Directory.CreateDirectory(parent);

                        string tmpPath = destPath + ".tmp";
                        File.WriteAllBytes(tmpPath, data);
                        if (File.Exists(destPath)) File.Delete(destPath);
                        File.Move(tmpPath, destPath);

                        int pct = 25 + (int)Math.Round(((i + 1.0) / fileCount) * 55.0);
                        if (progress != null) progress(pct, AppLocalization.F(lang, "setup_step_extract_fmt", safeRel));
                    }
                }
            }
        }
    }

    internal sealed class SetupWizardForm : Form
    {
        private readonly Label _lblTitle;
        private readonly Label _lblSub;
        private readonly Label _lblLang;
        private readonly ComboBox _cmbLang;
        private readonly Label _lblPath;
        private readonly TextBox _txtPath;
        private readonly CheckBox _chkDesktop;
        private readonly CheckBox _chkStartMenu;
        private readonly CheckBox _chkAutoStart;
        private readonly CheckBox _chkLaunch;
        private readonly ProgressBar _progress;
        private readonly Label _lblStep;
        private readonly Button _btnInstall;
        private readonly Button _btnBrowse;
        private readonly Button _btnCancel;
        private readonly TableLayoutPanel _btnBar;

        private string _language;
        private bool _updatingLang;
        private bool _installing;
        private bool _completed;

        public SetupWizardForm(InstallOptions defaults)
        {
            _language = AppLocalization.NormalizeCode(defaults != null ? defaults.Language : null);
            bool isRtl = AppLocalization.IsRtl(_language);

            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Size = new Size(640, 535);
            MinimumSize = new Size(600, 505);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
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
                RowCount = 2,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Color.FromArgb(248, 250, 252)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.FromArgb(15, 118, 110),
                Padding = new Padding(16, 12, 16, 10),
                Margin = new Padding(0)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

            _lblTitle = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 11.2f, FontStyle.Bold),
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _lblSub = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 8.5f),
                ForeColor = Color.FromArgb(204, 251, 241),
                TextAlign = ContentAlignment.MiddleLeft
            };
            header.Controls.Add(_lblTitle, 0, 0);
            header.Controls.Add(_lblSub, 0, 1);

            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 10,
                Padding = new Padding(18, 14, 18, 16),
                Margin = new Padding(0),
                BackColor = Color.FromArgb(248, 250, 252)
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36)); // langRow
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 26)); // lblPath
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36)); // pathRow
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); // chkDesktop
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); // chkStartMenu
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); // chkAutoStart
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); // chkLaunch
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28)); // lblStep
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 26)); // progress
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // button bar

            var langRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 6),
                Padding = new Padding(0),
                BackColor = Color.Transparent
            };
            langRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            langRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            langRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
            langRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _lblLang = new Label
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 9.0f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 10, 0)
            };

            _cmbLang = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.0f),
                ForeColor = Color.FromArgb(15, 23, 42),
                BackColor = Color.White,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 2, 0, 2),
                AccessibleName = "Setup Language"
            };
            IList<LanguageOption> langs = AppLocalization.SupportedLanguages;
            for (int i = 0; i < langs.Count; i++) _cmbLang.Items.Add(langs[i]);
            _cmbLang.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingLang || _installing) return;
                var sel = _cmbLang.SelectedItem as LanguageOption;
                if (sel != null)
                {
                    _language = sel.Code;
                    ApplyLanguage(_language);
                }
            };

            langRow.Controls.Add(_lblLang, 0, 0);
            langRow.Controls.Add(_cmbLang, 1, 0);

            _lblPath = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 9.0f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            var pathRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 2, 0, 6),
                BackColor = Color.Transparent
            };
            pathRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));

            _txtPath = new TextBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                RightToLeft = RightToLeft.No,
                Text = defaults != null ? defaults.TargetDir : ""
            };

            _btnBrowse = new Button
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 1, 0, 1),
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = Color.FromArgb(15, 23, 42),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _btnBrowse.FlatAppearance.BorderColor = Color.FromArgb(100, 116, 139);
            _btnBrowse.Click += (s, e) =>
            {
                using (var fbd = new FolderBrowserDialog { SelectedPath = _txtPath.Text, Description = AppLocalization.T(_language, "setup_browse_desc") })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                    {
                        string sel = fbd.SelectedPath;
                        if (!sel.EndsWith("MultiSpeakerSync", StringComparison.OrdinalIgnoreCase))
                            sel = Path.Combine(sel, "MultiSpeakerSync");
                        _txtPath.Text = sel;
                    }
                }
            };
            pathRow.Controls.Add(_txtPath, 0, 0);
            pathRow.Controls.Add(_btnBrowse, 1, 0);

            bool defDesk = defaults == null || defaults.CreateDesktopShortcut;
            bool defStart = defaults == null || defaults.CreateStartMenuShortcut;
            bool defAuto = defaults == null || defaults.EnableAutoStart;
            bool defRun = defaults != null && defaults.LaunchAfterInstall;

            _chkDesktop = MakeOptionCheck("", defDesk);
            _chkStartMenu = MakeOptionCheck("", defStart);
            _chkAutoStart = MakeOptionCheck("", defAuto);
            _chkLaunch = MakeOptionCheck("", defRun);

            _lblStep = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 8.5f),
                ForeColor = Color.FromArgb(51, 65, 85),
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 6, 0, 0)
            };

            _progress = new ProgressBar
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 6),
                Minimum = 0,
                Maximum = 100,
                RightToLeft = RightToLeft.No
            };

            _btnBar = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 8, 0, 0),
                BackColor = Color.Transparent
            };
            _btnBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _btnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            _btnInstall = new Button
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 8, 0),
                Font = new Font("Tahoma", 9.5f, FontStyle.Bold),
                BackColor = Color.FromArgb(15, 118, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _btnInstall.FlatAppearance.BorderSize = 1;
            _btnInstall.FlatAppearance.BorderColor = Color.FromArgb(17, 94, 89);
            _btnInstall.Click += BtnInstall_Click;

            _btnCancel = new Button
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(8, 0, 0, 0),
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = Color.FromArgb(15, 23, 42),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _btnCancel.FlatAppearance.BorderSize = 1;
            _btnCancel.FlatAppearance.BorderColor = Color.FromArgb(100, 116, 139);
            _btnCancel.Click += (s, e) => { if (!_installing) Close(); };

            _btnBar.Controls.Add(_btnInstall, 0, 0);
            _btnBar.Controls.Add(_btnCancel, 1, 0);

            body.Controls.Add(langRow, 0, 0);
            body.Controls.Add(_lblPath, 0, 1);
            body.Controls.Add(pathRow, 0, 2);
            body.Controls.Add(_chkDesktop, 0, 3);
            body.Controls.Add(_chkStartMenu, 0, 4);
            body.Controls.Add(_chkAutoStart, 0, 5);
            body.Controls.Add(_chkLaunch, 0, 6);
            body.Controls.Add(_lblStep, 0, 7);
            body.Controls.Add(_progress, 0, 8);
            body.Controls.Add(_btnBar, 0, 9);

            root.Controls.Add(header, 0, 0);
            root.Controls.Add(body, 0, 1);
            Controls.Add(root);

            ApplyLanguage(_language);
        }

        public void SetLanguage(string langCode)
        {
            _language = AppLocalization.NormalizeCode(langCode);
            ApplyLanguage(_language);
        }

        private void ApplyLanguage(string langCode)
        {
            string lang = AppLocalization.NormalizeCode(langCode);
            AppLocalization.CurrentLanguage = lang;
            bool isRtl = AppLocalization.IsRtl(lang);
            RightToLeft rtlVal = isRtl ? RightToLeft.Yes : RightToLeft.No;

            _updatingLang = true;
            SuspendLayout();
            try
            {
                if (RightToLeft != rtlVal) RightToLeft = rtlVal;
                if (RightToLeftLayout != isRtl) RightToLeftLayout = isRtl;

                Text = AppLocalization.T(lang, "setup_win_title");
                _lblTitle.Text = AppLocalization.T(lang, "setup_banner_title");
                string ver = isRtl ? ("\u200E" + InstallerConstants.AppVersion + "\u200E") : InstallerConstants.AppVersion;
                _lblSub.Text = AppLocalization.F(lang, "setup_banner_sub_fmt", ver);
                _lblLang.Text = AppLocalization.T(lang, "setup_lbl_lang");
                _lblPath.Text = AppLocalization.T(lang, "setup_lbl_path");
                _btnBrowse.Text = AppLocalization.T(lang, "setup_btn_browse");
                _chkDesktop.Text = AppLocalization.T(lang, "setup_chk_desktop");
                _chkStartMenu.Text = AppLocalization.T(lang, "setup_chk_startmenu");
                _chkAutoStart.Text = AppLocalization.T(lang, "setup_chk_autostart");
                _chkLaunch.Text = AppLocalization.T(lang, "setup_chk_launch");
                if (!_installing && !_completed)
                    _lblStep.Text = AppLocalization.T(lang, "setup_st_ready");
                _btnInstall.Text = AppLocalization.T(lang, _completed ? "setup_btn_finish" : "setup_btn_install");
                _btnCancel.Text = AppLocalization.T(lang, "setup_btn_cancel");

                for (int i = 0; i < _cmbLang.Items.Count; i++)
                {
                    var opt = _cmbLang.Items[i] as LanguageOption;
                    if (opt != null && string.Equals(opt.Code, lang, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_cmbLang.SelectedIndex != i) _cmbLang.SelectedIndex = i;
                        break;
                    }
                }
            }
            finally
            {
                _updatingLang = false;
                ResumeLayout(true);
            }
        }

        private static CheckBox MakeOptionCheck(string text, bool isChecked)
        {
            return new CheckBox
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Text = text,
                Checked = isChecked,
                Cursor = Cursors.Hand
            };
        }

        private void BtnInstall_Click(object sender, EventArgs e)
        {
            if (_completed)
            {
                Close();
                return;
            }
            if (_installing) return;

            string dir = (_txtPath.Text ?? "").Trim();
            string lang = _language;
            string errMsg;
            if (!SetupApp.ValidateTargetDirectory(dir, lang, out errMsg))
            {
                MessageBox.Show(errMsg, AppLocalization.T(lang, "setup_err_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _installing = true;
            _cmbLang.Enabled = false;
            _btnInstall.Enabled = false;
            _btnBrowse.Enabled = false;
            _btnCancel.Enabled = false;
            _txtPath.Enabled = false;
            _chkDesktop.Enabled = false;
            _chkStartMenu.Enabled = false;
            _chkAutoStart.Enabled = false;
            _chkLaunch.Enabled = false;

            var opts = new InstallOptions
            {
                TargetDir = dir,
                CreateDesktopShortcut = _chkDesktop.Checked,
                CreateStartMenuShortcut = _chkStartMenu.Checked,
                EnableAutoStart = _chkAutoStart.Checked,
                LaunchAfterInstall = _chkLaunch.Checked,
                Silent = false,
                Language = lang
            };

            var worker = new Thread(() =>
            {
                try
                {
                    SetupApp.PerformInstall(opts, (pct, msg) =>
                    {
                        if (IsHandleCreated && !IsDisposed)
                        {
                            BeginInvoke((Action)(() =>
                            {
                                _progress.Value = Math.Max(0, Math.Min(100, pct));
                                _lblStep.Text = msg;
                            }));
                        }
                    });
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _installing = false;
                            _completed = true;
                            _progress.Value = 100;
                            _lblStep.Text = AppLocalization.T(lang, "setup_st_done");
                            _lblStep.ForeColor = Color.FromArgb(20, 83, 45);
                            _btnCancel.Visible = false;
                            _btnBar.SetColumnSpan(_btnInstall, 2);
                            _btnInstall.Margin = new Padding(0);
                            _btnInstall.Text = AppLocalization.T(lang, "setup_btn_finish");
                            _btnInstall.Enabled = true;
                        }));
                    }
                }
                catch (Exception ex)
                {
                    SetupApp.WriteSetupLog("Install GUI error: " + ex);
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _installing = false;
                            _cmbLang.Enabled = true;
                            _btnInstall.Enabled = true;
                            _btnBrowse.Enabled = true;
                            _btnCancel.Enabled = true;
                            _txtPath.Enabled = true;
                            _chkDesktop.Enabled = true;
                            _chkStartMenu.Enabled = true;
                            _chkAutoStart.Enabled = true;
                            _chkLaunch.Enabled = true;
                            _lblStep.Text = AppLocalization.F(lang, "setup_st_err_fmt", ex.Message);
                            _lblStep.ForeColor = Color.FromArgb(153, 27, 27);
                            MessageBox.Show(
                                AppLocalization.F(lang, "setup_err_install_fmt", ex.Message),
                                AppLocalization.T(lang, "setup_err_title"),
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Error);
                        }));
                    }
                }
            })
            { IsBackground = true };
            worker.Start();
        }
    }

    internal static class SetupApp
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

            Application.ThreadException += (s, e) => WriteSetupLog("Setup ThreadException: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => WriteSetupLog("Setup UnhandledException: " + e.ExceptionObject);

            InstallOptions opts = ParseArgs(args);
            AppLocalization.CurrentLanguage = opts.Language;

            if (opts.Silent)
            {
                string err;
                if (!ValidateTargetDirectory(opts.TargetDir, opts.Language, out err))
                {
                    WriteSetupLog("Silent validate error: " + err);
                    return 2;
                }
                try
                {
                    PerformInstall(opts, null);
                    return 0;
                }
                catch (Exception ex)
                {
                    WriteSetupLog("Silent install failed: " + ex);
                    return 1;
                }
            }

            Application.Run(new SetupWizardForm(opts));
            return 0;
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

        public static void WriteSetupLog(string text)
        {
            try
            {
                string logPath = Path.Combine(Path.GetTempPath(), "MultiSpeaker-Setup.log");
                string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                File.AppendAllText(logPath, ts + " " + text + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private static InstallOptions ParseArgs(string[] args)
        {
            string defaultDir = Path.Combine(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                "MultiSpeakerSync");

            var opts = new InstallOptions
            {
                TargetDir = defaultDir,
                CreateDesktopShortcut = true,
                CreateStartMenuShortcut = true,
                EnableAutoStart = true,
                LaunchAfterInstall = true,
                Silent = false,
                Language = AppLocalization.DefaultLanguage
            };

            if (args == null) return opts;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (a.Equals("/SILENT", StringComparison.OrdinalIgnoreCase) || a.Equals("/VERYSILENT", StringComparison.OrdinalIgnoreCase))
                    opts.Silent = true;
                else if (a.StartsWith("/DIR=", StringComparison.OrdinalIgnoreCase))
                    opts.TargetDir = a.Substring(5).Trim('"');
                else if (a.StartsWith("/LANG=", StringComparison.OrdinalIgnoreCase))
                    opts.Language = AppLocalization.NormalizeCode(a.Substring(6).Trim('"'));
                else if (a.Equals("/DESKTOP=0", StringComparison.OrdinalIgnoreCase)) opts.CreateDesktopShortcut = false;
                else if (a.Equals("/DESKTOP=1", StringComparison.OrdinalIgnoreCase)) opts.CreateDesktopShortcut = true;
                else if (a.Equals("/STARTMENU=0", StringComparison.OrdinalIgnoreCase)) opts.CreateStartMenuShortcut = false;
                else if (a.Equals("/STARTMENU=1", StringComparison.OrdinalIgnoreCase)) opts.CreateStartMenuShortcut = true;
                else if (a.Equals("/AUTOSTART=0", StringComparison.OrdinalIgnoreCase)) opts.EnableAutoStart = false;
                else if (a.Equals("/AUTOSTART=1", StringComparison.OrdinalIgnoreCase)) opts.EnableAutoStart = true;
                else if (a.Equals("/RUN=0", StringComparison.OrdinalIgnoreCase)) opts.LaunchAfterInstall = false;
                else if (a.Equals("/RUN=1", StringComparison.OrdinalIgnoreCase)) opts.LaunchAfterInstall = true;
            }
            return opts;
        }

        public static bool ValidateTargetDirectory(string dir, out string errorMsg)
        {
            return ValidateTargetDirectory(dir, AppLocalization.CurrentLanguage, out errorMsg);
        }

        public static bool ValidateTargetDirectory(string dir, string langCode, out string errorMsg)
        {
            string lang = AppLocalization.NormalizeCode(langCode);
            errorMsg = "";
            if (string.IsNullOrEmpty(dir))
            {
                errorMsg = AppLocalization.T(lang, "setup_val_empty");
                return false;
            }
            try
            {
                string full = Path.GetFullPath(dir);
                string root = Path.GetPathRoot(full);
                if (string.Equals(full.TrimEnd('\\'), (root ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    errorMsg = AppLocalization.T(lang, "setup_val_root");
                    return false;
                }
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (full.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                {
                    errorMsg = AppLocalization.T(lang, "setup_val_win");
                    return false;
                }
                Directory.CreateDirectory(full);
                string probe = Path.Combine(full, ".write_test.tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = AppLocalization.F(lang, "setup_val_unwritable_fmt", ex.Message);
                return false;
            }
        }

        public static void PerformInstall(InstallOptions opts, Action<int, string> progress)
        {
            string lang = AppLocalization.NormalizeCode(opts != null ? opts.Language : null);
            if (progress != null) progress(10, AppLocalization.T(lang, "setup_step_stop"));
            InstanceStopper.StopRunningGracefully(opts.TargetDir);
            RegistryCleanup.CleanAutoStartEntries();

            if (progress != null) progress(20, AppLocalization.T(lang, "setup_step_prep"));
            string targetDir = Path.GetFullPath(opts.TargetDir);
            Directory.CreateDirectory(targetDir);

            PayloadExtractor.ExtractVerified(targetDir, lang, progress);

            string mainExe = Path.Combine(targetDir, "MultiSpeaker.exe");
            string uninstallExe = Path.Combine(targetDir, "Uninstall.exe");

            SeedInitialLanguageIfMissing(lang);

            if (progress != null) progress(85, AppLocalization.T(lang, "setup_step_reg"));
            RegisterUninstallEntry(targetDir, mainExe, uninstallExe);

            if (opts.CreateStartMenuShortcut)
            {
                string startFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    InstallerConstants.StartMenuFolderName);
                try { File.Delete(Path.Combine(startFolder, InstallerConstants.LegacyUninstallShortcutName)); } catch { }
                ShellLinkHelper.CreateShortcut(
                    Path.Combine(startFolder, InstallerConstants.ShortcutName),
                    mainExe, "", targetDir, AppLocalization.T(lang, "setup_sc_desc_app"), mainExe);
                ShellLinkHelper.CreateShortcut(
                    Path.Combine(startFolder, InstallerConstants.UninstallShortcutName),
                    uninstallExe, "", targetDir, AppLocalization.T(lang, "setup_sc_desc_uninst"), uninstallExe);
            }

            if (opts.CreateDesktopShortcut)
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                ShellLinkHelper.CreateShortcut(
                    Path.Combine(desktop, InstallerConstants.ShortcutName),
                    mainExe, "", targetDir, AppLocalization.T(lang, "setup_sc_desc_app"), mainExe);
            }

            if (opts.EnableAutoStart)
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(InstallerConstants.RunRegPath))
                {
                    if (k != null) k.SetValue(InstallerConstants.RunValueName, "\"" + mainExe + "\" --minimized");
                }
            }

            if (progress != null) progress(95, AppLocalization.T(lang, "setup_step_fin"));
            if (opts.LaunchAfterInstall && File.Exists(mainExe))
            {
                Process.Start(new ProcessStartInfo(mainExe, "--init-lang=" + lang) { WorkingDirectory = targetDir, UseShellExecute = true });
            }
        }

        private static void SeedInitialLanguageIfMissing(string langCode)
        {
            try
            {
                string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiSpeakerSync");
                string cfgPath = Path.Combine(appData, "settings.json");
                if (File.Exists(cfgPath)) return;

                string safeLang = AppLocalization.NormalizeCode(langCode);
                if (!Directory.Exists(appData)) Directory.CreateDirectory(appData);
                string json = "{\"SchemaVersion\":2,\"MirrorEnabled\":true,\"AutoFollowAudio\":true,\"MasterVolumeLink\":false,\"RestoreDefaultOnExit\":true,\"PreferredAnchorId\":\"\",\"Language\":\"" + safeLang + "\"}";
                File.WriteAllText(cfgPath, json, Encoding.UTF8);
            }
            catch { }
        }

        private static void RegisterUninstallEntry(string targetDir, string mainExe, string uninstallExe)
        {
            long totalBytes = 0;
            foreach (string f in Directory.GetFiles(targetDir))
                totalBytes += new FileInfo(f).Length;
            int sizeKb = Math.Max(100, (int)(totalBytes / 1024));

            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(InstallerConstants.UninstallRegPath))
            {
                if (k == null) return;
                k.SetValue("DisplayName", InstallerConstants.AppDisplayName);
                k.SetValue("DisplayVersion", InstallerConstants.AppVersion);
                k.SetValue("Publisher", InstallerConstants.Publisher);
                k.SetValue("URLInfoAbout", "https://github.com/moein1213/MultiSpeakerSync");
                k.SetValue("DisplayIcon", mainExe + ",0");
                k.SetValue("InstallLocation", targetDir);
                k.SetValue("UninstallString", "\"" + uninstallExe + "\"");
                k.SetValue("QuietUninstallString", "\"" + uninstallExe + "\" /SILENT");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                k.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }
    }
}
