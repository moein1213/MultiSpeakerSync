using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using MultiSpeakerSync.Domain;
using MultiSpeakerSync.Infrastructure;

namespace MultiSpeakerSync.UI
{
    public sealed class MainForm : Form
    {
        public const string AuthorGithubUrl = "https://github.com/moein1213";
        private const string AuthorName = "Moein Eshaghian";
        private const string AuthorCreditText = "Multi-Speaker Sync v2.0 \u2022 Created by " + AuthorName;

        private readonly AudioMirrorEngine _engine;
        private readonly Dictionary<string, SpeakerCardControl> _cardById = new Dictionary<string, SpeakerCardControl>(StringComparer.OrdinalIgnoreCase);

        private MenuStrip _menuStrip;
        private ToolStripMenuItem _menuControlGroup;
        private ToolStripMenuItem _menuToggleMirror;
        private ToolStripMenuItem _menuRescan;
        private ToolStripMenuItem _menuHide;
        private ToolStripMenuItem _menuExit;
        private ToolStripMenuItem _menuSpeakersGroup;
        private ToolStripMenuItem _menuAllOn;
        private ToolStripMenuItem _menuAllOff;
        private ToolStripMenuItem _menuMasterLink;
        private ToolStripMenuItem _menuAutoAnchor;
        private ToolStripMenuItem _menuSyncGroup;
        private ToolStripMenuItem _menuChime;
        private ToolStripMenuItem _menuMetronome;
        private ToolStripMenuItem _menuResetDelay;
        private ToolStripMenuItem _menuShowSyncTab;
        private ToolStripMenuItem _menuToolsGroup;
        private ToolStripMenuItem _menuLanguageGroup;
        private readonly Dictionary<string, ToolStripMenuItem> _menuLangItems = new Dictionary<string, ToolStripMenuItem>(StringComparer.OrdinalIgnoreCase);
        private ToolStripMenuItem _menuWinSound;
        private ToolStripMenuItem _menuLogs;
        private ToolStripMenuItem _menuCopyDiag;
        private ToolStripMenuItem _menuGuide;

        private NotifyIcon _tray;
        private Icon _trayIconActive;
        private Icon _trayIconPaused;
        private ToolStripMenuItem _trayOpenItem;
        private ToolStripMenuItem _traySpeakersMenu;
        private ToolStripMenuItem _trayAnchorMenu;
        private ToolStripMenuItem _trayToggleItem;
        private ToolStripMenuItem _trayMetronomeItem;
        private ToolStripMenuItem _trayChimeItem;
        private ToolStripMenuItem _trayWinSoundItem;
        private ToolStripMenuItem _trayExitItem;

        private Label _lblStatusBadge;
        private Label _lblSignalPrefix;
        private Label _lblSignalDevice;
        private ProgressBar _peakBar;
        private Button _btnMasterToggle;
        private Button _btnQuickChime;
        private Button _btnMinimizeTray;

        private Panel _alertPanel;
        private Label _lblAlertText;
        private Button _btnAlertAction;
        private string _alertActionKind = "";
        private string _alertTargetDeviceId = "";

        private CheckBox _chkMasterVolumeLink;
        private Label _lblSpeakerSummary;
        private Button _btnRescan;
        private Button _btnEnableAll;
        private Button _btnDisableAll;
        private FlowLayoutPanel _cardsFlow;
        private Panel _emptyStatePanel;
        private Label _emptyLbl;
        private Button _emptyBtn;

        private TabControl _tabControl;
        private TabPage _tabSpeakers;
        private TabPage _tabSync;
        private TabPage _tabSettings;
        private Label _lblCalHelp;
        private Button _btnCalChimeAll;
        private Button _btnCalMetronome;
        private Button _btnResetDelays;
        private Button _btnAutoAnchor;
        private Label _lblCalStatus;
        private ListView _lvTelemetry;

        private Label _lblLanguageTitle;
        private ComboBox _cmbLanguage;
        private CheckBox _chkAutoStart;
        private CheckBox _chkAutoFollow;
        private CheckBox _chkRestoreDefault;
        private CheckBox _chkSettingsMasterVolLink;
        private Button _btnWinSound;
        private Button _btnOpenLogs;
        private Button _btnCopyDiag;
        private Button _btnExitApp;
        private Label _lblSettingsFeedback;
        private Label _lblSettingsPath;
        private TextBox _txtGuide;
        private LinkLabel _lnkAuthor;
        private ToolTip _toolTip;

        private bool _reallyClose = false;
        private bool _allowVisible;
        private bool _updatingUi = false;
        private int _uiRefreshPending = 0;
        private string _appliedLanguage = "";
        private bool _showingDefaultPathFeedback = true;

        public MainForm(AudioMirrorEngine engine, bool startMinimized)
        {
            _engine = engine;
            _allowVisible = !startMinimized;

            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            KeyPreview = true;

            _trayIconActive = CreateTrayBadgeIcon(true);
            _trayIconPaused = CreateTrayBadgeIcon(false);

            string initLang = AppLocalization.NormalizeCode(_engine.GetSnapshot().Language);
            AppLocalization.CurrentLanguage = initLang;

            BuildLayout(initLang);
            BuildTrayMenu(initLang);

            _engine.StateChanged += QueueRefreshUI;
            if (_engine.Calibration != null)
                _engine.Calibration.StateChanged += QueueRefreshUI;

            Resize += (s, e) =>
            {
                ResizeCardsToFit();
                ResizeTelemetryColumns();
            };
            KeyDown += MainForm_KeyDown;

            RefreshUI();
        }

        public void ShowAndFocus()
        {
            _allowVisible = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            ResizeCardsToFit();
            ResizeTelemetryColumns();
        }

        public void RequestGracefulExit()
        {
            _reallyClose = true;
            Close();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!_allowVisible)
            {
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                _allowVisible = false;
                Hide();
                return;
            }

            _engine.StateChanged -= QueueRefreshUI;
            if (_engine.Calibration != null)
                _engine.Calibration.StateChanged -= QueueRefreshUI;

            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }
            if (_trayIconActive != null) { _trayIconActive.Dispose(); _trayIconActive = null; }
            if (_trayIconPaused != null) { _trayIconPaused.Dispose(); _trayIconPaused = null; }
            if (_toolTip != null) { _toolTip.Dispose(); _toolTip = null; }
            base.OnFormClosing(e);
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                _engine.RequestRescanAndRetry();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                if (_engine.Calibration != null && _engine.Calibration.IsRunning)
                {
                    _engine.Calibration.Stop();
                }
                else
                {
                    _allowVisible = false;
                    Hide();
                }
                e.Handled = true;
            }
        }

        private void BuildLayout(string initLang)
        {
            bool isRtl = AppLocalization.IsRtl(initLang);
            Text = AppLocalization.T(initLang, "app_window_title");
            Size = new Size(920, 770);
            MinimumSize = new Size(800, 680);
            StartPosition = FormStartPosition.CenterScreen;
            RightToLeft = isRtl ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = isRtl;
            Font = new Font("Tahoma", 9.0f);
            BackColor = ThemeTokens.CanvasBg;
            ForeColor = ThemeTokens.TextPrimary;

            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                Icon = assoc ?? _trayIconActive;
            }
            catch
            {
                Icon = _trayIconActive;
            }

            _menuStrip = BuildTopMenuStrip(initLang);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(12, 8, 12, 12),
                Margin = new Padding(0),
                BackColor = ThemeTokens.CanvasBg
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 148));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            root.Controls.Add(BuildHeaderPanel(), 0, 0);
            root.Controls.Add(BuildTabControl(initLang), 0, 1);

            Controls.Add(root);
            Controls.Add(_menuStrip);
            MainMenuStrip = _menuStrip;
            ResizeTelemetryColumns();
            Shown += (s, e) => { ResizeCardsToFit(); ResizeTelemetryColumns(); };
        }

        private MenuStrip BuildTopMenuStrip(string lang)
        {
            var strip = new MenuStrip
            {
                Dock = DockStyle.Top,
                BackColor = ThemeTokens.SurfaceBg,
                ForeColor = ThemeTokens.TextPrimary,
                RightToLeft = AppLocalization.IsRtl(lang) ? RightToLeft.Yes : RightToLeft.No,
                Font = new Font("Tahoma", 8.8f),
                Padding = new Padding(6, 2, 6, 2)
            };

            _menuControlGroup = new ToolStripMenuItem();
            _menuToggleMirror = new ToolStripMenuItem("", null, (s, e) => ToggleMirror());
            _menuRescan = new ToolStripMenuItem("", null, (s, e) => _engine.RequestRescanAndRetry());
            _menuHide = new ToolStripMenuItem("", null, (s, e) => { _allowVisible = false; Hide(); });
            _menuExit = new ToolStripMenuItem("", null, (s, e) => RequestGracefulExit());
            _menuControlGroup.DropDownItems.AddRange(new ToolStripItem[]
            {
                _menuToggleMirror, _menuRescan, new ToolStripSeparator(), _menuHide, _menuExit
            });

            _menuSpeakersGroup = new ToolStripMenuItem();
            _menuAllOn = new ToolStripMenuItem("", null, (s, e) => _engine.SetAllDevicesEnabled(true));
            _menuAllOff = new ToolStripMenuItem("", null, (s, e) => _engine.SetAllDevicesEnabled(false));
            _menuMasterLink = new ToolStripMenuItem("", null, (s, e) =>
            {
                DiagnosticSnapshot snap = _engine.GetSnapshot();
                _engine.SetMasterVolumeLink(!snap.MasterVolumeLink);
            });
            _menuAutoAnchor = new ToolStripMenuItem("", null, (s, e) => _engine.UseAutoAnchor());
            _menuSpeakersGroup.DropDownItems.AddRange(new ToolStripItem[]
            {
                _menuAllOn, _menuAllOff, new ToolStripSeparator(), _menuMasterLink, _menuAutoAnchor
            });

            _menuSyncGroup = new ToolStripMenuItem();
            _menuChime = new ToolStripMenuItem("", null, (s, e) => _engine.Calibration.StartChimeAll());
            _menuMetronome = new ToolStripMenuItem("", null, (s, e) => _engine.Calibration.StartMetronome1Hz());
            _menuResetDelay = new ToolStripMenuItem("", null, (s, e) => _engine.ResetCurrentPairDelaysToDefault());
            _menuShowSyncTab = new ToolStripMenuItem("", null, (s, e) =>
            {
                if (_tabControl != null && _tabControl.TabPages.Count > 1) _tabControl.SelectedIndex = 1;
            });
            _menuSyncGroup.DropDownItems.AddRange(new ToolStripItem[]
            {
                _menuChime, _menuMetronome, _menuResetDelay, new ToolStripSeparator(), _menuShowSyncTab
            });

            _menuToolsGroup = new ToolStripMenuItem();
            _menuLanguageGroup = new ToolStripMenuItem();
            IList<LanguageOption> langs = AppLocalization.SupportedLanguages;
            for (int i = 0; i < langs.Count; i++)
            {
                string code = langs[i].Code;
                var item = new ToolStripMenuItem(langs[i].DisplayName, null, (s, e) => _engine.SetLanguage(code));
                _menuLangItems[code] = item;
                _menuLanguageGroup.DropDownItems.Add(item);
            }
            _menuWinSound = new ToolStripMenuItem("", null, (s, e) => OpenWindowsSoundSettings());
            _menuLogs = new ToolStripMenuItem("", null, (s, e) => OpenLogFolder());
            _menuCopyDiag = new ToolStripMenuItem("", null, (s, e) =>
            {
                CopyDiagnosticsToClipboard();
                if (_tabControl != null && _tabControl.TabPages.Count > 2) _tabControl.SelectedIndex = 2;
            });
            _menuGuide = new ToolStripMenuItem("", null, (s, e) =>
            {
                if (_tabControl != null && _tabControl.TabPages.Count > 2) _tabControl.SelectedIndex = 2;
            });
            _menuToolsGroup.DropDownItems.AddRange(new ToolStripItem[]
            {
                _menuLanguageGroup, new ToolStripSeparator(), _menuWinSound, _menuLogs, _menuCopyDiag, new ToolStripSeparator(), _menuGuide
            });

            strip.Items.AddRange(new ToolStripItem[] { _menuControlGroup, _menuSpeakersGroup, _menuSyncGroup, _menuToolsGroup });
            return strip;
        }

        private Control BuildHeaderPanel()
        {
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(10),
                Margin = new Padding(0, 0, 0, 10),
                BackColor = ThemeTokens.SurfaceBg,
                BorderStyle = BorderStyle.FixedSingle
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _lblStatusBadge = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 10.0f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = ThemeTokens.SuccessBg,
                ForeColor = ThemeTokens.SuccessFg,
                BorderStyle = BorderStyle.FixedSingle
            };

            var signalRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 0),
                BackColor = Color.Transparent
            };
            signalRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            signalRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72));
            signalRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));

            // Split Persian prefix and LTR device name so English parentheses (R) never invert under GDI Bidi.
            var signalBox = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(6, 0, 6, 0),
                BackColor = ThemeTokens.SurfaceMutedBg,
                BorderStyle = BorderStyle.FixedSingle
            };
            signalBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            signalBox.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            signalBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _lblSignalPrefix = new Label
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ThemeTokens.TextSecondary,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 4, 0)
            };

            _lblSignalDevice = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                RightToLeft = RightToLeft.No,
                ForeColor = ThemeTokens.TextPrimary,
                BackColor = Color.Transparent,
                AutoEllipsis = true
            };

            signalBox.Controls.Add(_lblSignalPrefix, 0, 0);
            signalBox.Controls.Add(_lblSignalDevice, 1, 0);

            _peakBar = new ProgressBar
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Margin = new Padding(6, 4, 0, 4),
                RightToLeft = RightToLeft.No,
                Style = ProgressBarStyle.Continuous,
                AccessibleName = AppLocalization.T("a11y_peak")
            };

            signalRow.Controls.Add(signalBox, 0, 0);
            signalRow.Controls.Add(_peakBar, 1, 0);

            var actionRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0, 6, 0, 0),
                BackColor = Color.Transparent
            };
            actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));

            _btnMasterToggle = MakeButton("", ThemeTokens.AccentBg, Color.White);
            _btnMasterToggle.Dock = DockStyle.Fill;
            _btnMasterToggle.Margin = new Padding(0, 0, 6, 0);
            _btnMasterToggle.Click += (s, e) => ToggleMirror();

            _btnQuickChime = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnQuickChime.Dock = DockStyle.Fill;
            _btnQuickChime.Margin = new Padding(0, 0, 6, 0);
            _btnQuickChime.Click += (s, e) => _engine.Calibration.StartChimeAll();

            _btnMinimizeTray = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnMinimizeTray.Dock = DockStyle.Fill;
            _btnMinimizeTray.Margin = new Padding(0);
            _btnMinimizeTray.Click += (s, e) => { _allowVisible = false; Hide(); };

            actionRow.Controls.Add(_btnMasterToggle, 0, 0);
            actionRow.Controls.Add(_btnQuickChime, 1, 0);
            actionRow.Controls.Add(_btnMinimizeTray, 2, 0);

            header.Controls.Add(_lblStatusBadge, 0, 0);
            header.Controls.Add(signalRow, 0, 1);
            header.Controls.Add(actionRow, 0, 2);
            return header;
        }

        private void ToggleMirror()
        {
            DiagnosticSnapshot snap = _engine.GetSnapshot();
            _engine.SetMirrorEnabled(!snap.MirrorEnabled);
        }

        private Control BuildTabControl(string initLang)
        {
            _tabControl = new TabControl
            {
                Dock = DockStyle.Fill,
                RightToLeftLayout = AppLocalization.IsRtl(initLang),
                Font = new Font("Tahoma", 9.0f),
                Padding = new Point(12, 6)
            };

            _tabSpeakers = new TabPage(AppLocalization.T(initLang, "tab_speakers"))
            {
                BackColor = ThemeTokens.CanvasBg,
                ForeColor = ThemeTokens.TextPrimary,
                Padding = new Padding(8)
            };
            BuildSpeakersTab(_tabSpeakers);

            _tabSync = new TabPage(AppLocalization.T(initLang, "tab_sync"))
            {
                BackColor = ThemeTokens.CanvasBg,
                ForeColor = ThemeTokens.TextPrimary,
                Padding = new Padding(8)
            };
            BuildSyncTab(_tabSync, initLang);

            _tabSettings = new TabPage(AppLocalization.T(initLang, "tab_settings"))
            {
                BackColor = ThemeTokens.CanvasBg,
                ForeColor = ThemeTokens.TextPrimary,
                Padding = new Padding(8)
            };
            BuildSettingsTab(_tabSettings, initLang);

            _tabControl.TabPages.Add(_tabSpeakers);
            _tabControl.TabPages.Add(_tabSync);
            _tabControl.TabPages.Add(_tabSettings);
            return _tabControl;
        }

        private void BuildSpeakersTab(TabPage page)
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = ThemeTokens.CanvasBg
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var alertTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Height = 50,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(8, 6, 8, 6),
                Margin = new Padding(0, 0, 0, 8),
                BackColor = ThemeTokens.WarningBg,
                BorderStyle = BorderStyle.FixedSingle,
                Visible = false
            };
            alertTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            alertTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            alertTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188));
            _alertPanel = alertTable;

            _lblAlertText = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 8.5f, FontStyle.Bold),
                ForeColor = ThemeTokens.WarningFg,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            _btnAlertAction = MakeButton("", ThemeTokens.SurfaceBg, ThemeTokens.TextPrimary);
            _btnAlertAction.Dock = DockStyle.Fill;
            _btnAlertAction.Margin = new Padding(8, 2, 0, 2);
            _btnAlertAction.Click += AlertAction_Click;
            alertTable.Controls.Add(_lblAlertText, 0, 0);
            alertTable.Controls.Add(_btnAlertAction, 1, 0);

            // Unified toolbar with generous widths so labels never wrap or clip across all 9 languages.
            var tbGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 8),
                Padding = new Padding(8, 5, 8, 5),
                BackColor = ThemeTokens.SurfaceBg,
                BorderStyle = BorderStyle.FixedSingle
            };
            tbGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134)); // Master volume link
            tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126)); // Refresh List
            tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114)); // All On
            tbGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116)); // All Off

            _lblSpeakerSummary = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 9.0f, FontStyle.Bold),
                ForeColor = ThemeTokens.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            _chkMasterVolumeLink = new CheckBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 8.4f),
                ForeColor = ThemeTokens.TextSecondary,
                Cursor = Cursors.Hand,
                Margin = new Padding(4, 2, 4, 2)
            };
            _chkMasterVolumeLink.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _engine.SetMasterVolumeLink(_chkMasterVolumeLink.Checked);
            };

            _btnRescan = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnRescan.Dock = DockStyle.Fill;
            _btnRescan.Margin = new Padding(3, 1, 3, 1);
            _btnRescan.Click += (s, e) => _engine.RequestRescanAndRetry();

            _btnEnableAll = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnEnableAll.Dock = DockStyle.Fill;
            _btnEnableAll.Margin = new Padding(3, 1, 3, 1);
            _btnEnableAll.Click += (s, e) => _engine.SetAllDevicesEnabled(true);

            _btnDisableAll = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnDisableAll.Dock = DockStyle.Fill;
            _btnDisableAll.Margin = new Padding(3, 1, 0, 1);
            _btnDisableAll.Click += (s, e) => _engine.SetAllDevicesEnabled(false);

            tbGrid.Controls.Add(_lblSpeakerSummary, 0, 0);
            tbGrid.Controls.Add(_chkMasterVolumeLink, 1, 0);
            tbGrid.Controls.Add(_btnRescan, 2, 0);
            tbGrid.Controls.Add(_btnEnableAll, 3, 0);
            tbGrid.Controls.Add(_btnDisableAll, 4, 0);

            var listHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ThemeTokens.CanvasBg
            };

            _cardsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(2),
                BackColor = ThemeTokens.CanvasBg
            };

            _emptyStatePanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ThemeTokens.SurfaceBg,
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(24),
                Visible = false
            };
            _emptyLbl = new Label
            {
                Dock = DockStyle.Top,
                Height = 76,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Tahoma", 9.5f),
                ForeColor = ThemeTokens.TextSecondary
            };
            _emptyBtn = MakeButton("", ThemeTokens.AccentBg, Color.White);
            _emptyBtn.Size = new Size(210, 36);
            _emptyBtn.Anchor = AnchorStyles.Top;
            _emptyBtn.Click += (s, e) => _engine.RequestRescanAndRetry();
            var emptyBtnWrap = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            emptyBtnWrap.Controls.Add(_emptyBtn);
            _emptyStatePanel.Controls.Add(emptyBtnWrap);
            _emptyStatePanel.Controls.Add(_emptyLbl);

            listHost.Controls.Add(_cardsFlow);
            listHost.Controls.Add(_emptyStatePanel);

            grid.Controls.Add(_alertPanel, 0, 0);
            grid.Controls.Add(tbGrid, 0, 1);
            grid.Controls.Add(listHost, 0, 2);
            page.Controls.Add(grid);
        }

        private void BuildSyncTab(TabPage page, string initLang)
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = ThemeTokens.CanvasBg
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 152));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var calLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = ThemeTokens.SurfaceBg,
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(12),
                Margin = new Padding(0, 0, 0, 10)
            };
            calLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            calLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            calLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            calLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _lblCalHelp = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 8.6f),
                ForeColor = ThemeTokens.TextSecondary,
                Margin = new Padding(0, 0, 0, 6)
            };

            var btnRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Color.Transparent
            };
            btnRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            _btnCalMetronome = MakeButton("", ThemeTokens.AccentBg, Color.White);
            _btnCalMetronome.Dock = DockStyle.Fill;
            _btnCalMetronome.Margin = new Padding(0, 2, 6, 2);
            _btnCalMetronome.Click += (s, e) => _engine.Calibration.StartMetronome1Hz();

            _btnCalChimeAll = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnCalChimeAll.Dock = DockStyle.Fill;
            _btnCalChimeAll.Margin = new Padding(0, 2, 6, 2);
            _btnCalChimeAll.Click += (s, e) => _engine.Calibration.StartChimeAll();

            _btnResetDelays = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnResetDelays.Dock = DockStyle.Fill;
            _btnResetDelays.Margin = new Padding(0, 2, 6, 2);
            _btnResetDelays.Click += (s, e) => _engine.ResetCurrentPairDelaysToDefault();

            _btnAutoAnchor = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnAutoAnchor.Dock = DockStyle.Fill;
            _btnAutoAnchor.Margin = new Padding(0, 2, 0, 2);
            _btnAutoAnchor.Click += (s, e) => _engine.UseAutoAnchor();

            btnRow.Controls.Add(_btnCalMetronome, 0, 0);
            btnRow.Controls.Add(_btnCalChimeAll, 1, 0);
            btnRow.Controls.Add(_btnResetDelays, 2, 0);
            btnRow.Controls.Add(_btnAutoAnchor, 3, 0);

            _lblCalStatus = new Label
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 0, 0),
                Font = new Font("Tahoma", 8.5f, FontStyle.Bold),
                ForeColor = ThemeTokens.AccentText,
                TextAlign = ContentAlignment.MiddleLeft
            };

            calLayout.Controls.Add(_lblCalHelp, 0, 0);
            calLayout.Controls.Add(btnRow, 0, 1);
            calLayout.Controls.Add(_lblCalStatus, 0, 2);

            bool isRtl = AppLocalization.IsRtl(initLang);
            _lvTelemetry = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                BackColor = ThemeTokens.SurfaceBg,
                ForeColor = ThemeTokens.TextPrimary,
                RightToLeft = isRtl ? RightToLeft.Yes : RightToLeft.No,
                RightToLeftLayout = isRtl,
                Font = new Font("Tahoma", 8.5f)
            };
            _lvTelemetry.Columns.Add("", 210);
            _lvTelemetry.Columns.Add("", 92);
            _lvTelemetry.Columns.Add("", 70);
            _lvTelemetry.Columns.Add("", 108);
            _lvTelemetry.Columns.Add("", 155);
            _lvTelemetry.Columns.Add("", 120);

            grid.Controls.Add(calLayout, 0, 0);
            grid.Controls.Add(_lvTelemetry, 0, 1);
            page.Controls.Add(grid);
        }

        private void BuildSettingsTab(TabPage page, string initLang)
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = ThemeTokens.CanvasBg
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 166));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));

            var prefLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = ThemeTokens.SurfaceBg,
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(12, 6, 12, 6),
                Margin = new Padding(0, 0, 0, 8)
            };
            prefLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            prefLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            for (int r = 1; r < 5; r++) prefLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 25));

            var langRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Color.Transparent
            };
            langRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            langRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            langRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236));
            langRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _lblLanguageTitle = new Label
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = new Font("Tahoma", 9.0f, FontStyle.Bold),
                ForeColor = ThemeTokens.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 10, 0)
            };

            _cmbLanguage = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.0f),
                ForeColor = ThemeTokens.TextPrimary,
                BackColor = ThemeTokens.SurfaceBg,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 3, 0, 3),
                AccessibleName = "Interface Language"
            };
            IList<LanguageOption> langs = AppLocalization.SupportedLanguages;
            for (int i = 0; i < langs.Count; i++) _cmbLanguage.Items.Add(langs[i]);
            SelectComboLanguage(initLang);
            _cmbLanguage.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingUi) return;
                var sel = _cmbLanguage.SelectedItem as LanguageOption;
                if (sel != null)
                {
                    _showingDefaultPathFeedback = true;
                    _engine.SetLanguage(sel.Code);
                }
            };

            langRow.Controls.Add(_lblLanguageTitle, 0, 0);
            langRow.Controls.Add(_cmbLanguage, 1, 0);

            _chkAutoStart = MakeCheckBox("");
            _chkAutoStart.AutoSize = false;
            _chkAutoStart.Dock = DockStyle.Fill;
            _chkAutoStart.Checked = AutoStartService.IsEnabled();
            _chkAutoStart.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                AutoStartService.SetEnabled(_chkAutoStart.Checked, Application.ExecutablePath);
                _showingDefaultPathFeedback = false;
                SetSettingsFeedback(
                    AppLocalization.T(_chkAutoStart.Checked ? "set_autostart_on" : "set_autostart_off"),
                    null);
            };

            _chkAutoFollow = MakeCheckBox("");
            _chkAutoFollow.AutoSize = false;
            _chkAutoFollow.Dock = DockStyle.Fill;
            _chkAutoFollow.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _engine.SetAutoFollowAudio(_chkAutoFollow.Checked);
            };

            _chkRestoreDefault = MakeCheckBox("");
            _chkRestoreDefault.AutoSize = false;
            _chkRestoreDefault.Dock = DockStyle.Fill;
            _chkRestoreDefault.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _engine.SetRestoreDefaultOnExit(_chkRestoreDefault.Checked);
            };

            _chkSettingsMasterVolLink = MakeCheckBox("");
            _chkSettingsMasterVolLink.AutoSize = false;
            _chkSettingsMasterVolLink.Dock = DockStyle.Fill;
            _chkSettingsMasterVolLink.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _engine.SetMasterVolumeLink(_chkSettingsMasterVolLink.Checked);
            };

            prefLayout.Controls.Add(langRow, 0, 0);
            prefLayout.Controls.Add(_chkAutoStart, 0, 1);
            prefLayout.Controls.Add(_chkAutoFollow, 0, 2);
            prefLayout.Controls.Add(_chkRestoreDefault, 0, 3);
            prefLayout.Controls.Add(_chkSettingsMasterVolLink, 0, 4);

            var toolsGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 2,
                BackColor = ThemeTokens.SurfaceBg,
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(10, 6, 10, 6),
                Margin = new Padding(0, 0, 0, 8)
            };
            toolsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            toolsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            toolsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            toolsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            toolsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            toolsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _btnWinSound = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnWinSound.Dock = DockStyle.Fill;
            _btnWinSound.Margin = new Padding(0, 0, 6, 0);
            _btnWinSound.Click += (s, e) => OpenWindowsSoundSettings();

            _btnOpenLogs = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnOpenLogs.Dock = DockStyle.Fill;
            _btnOpenLogs.Margin = new Padding(0, 0, 6, 0);
            _btnOpenLogs.Click += (s, e) => OpenLogFolder();

            _btnCopyDiag = MakeButton("", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg);
            _btnCopyDiag.Dock = DockStyle.Fill;
            _btnCopyDiag.Margin = new Padding(0, 0, 6, 0);
            _btnCopyDiag.Click += (s, e) => CopyDiagnosticsToClipboard();

            _btnExitApp = MakeButton("", ThemeTokens.DangerBg, ThemeTokens.DangerFg);
            _btnExitApp.Dock = DockStyle.Fill;
            _btnExitApp.Margin = new Padding(0);
            _btnExitApp.Click += (s, e) => RequestGracefulExit();

            var feedbackHost = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 0),
                Padding = new Padding(0),
                BackColor = Color.Transparent
            };
            feedbackHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            feedbackHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            feedbackHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolsGrid.SetColumnSpan(feedbackHost, 4);

            _lblSettingsFeedback = new Label
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 0, 0, 0),
                Font = new Font("Tahoma", 8.2f),
                ForeColor = ThemeTokens.AccentText,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _lblSettingsPath = new Label
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                Font = new Font("Tahoma", 8.2f),
                ForeColor = ThemeTokens.AccentText,
                BackColor = Color.Transparent,
                RightToLeft = RightToLeft.No,
                TextAlign = AppLocalization.IsRtl(initLang) ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            feedbackHost.Controls.Add(_lblSettingsFeedback, 0, 0);
            feedbackHost.Controls.Add(_lblSettingsPath, 1, 0);

            toolsGrid.Controls.Add(_btnWinSound, 0, 0);
            toolsGrid.Controls.Add(_btnOpenLogs, 1, 0);
            toolsGrid.Controls.Add(_btnCopyDiag, 2, 0);
            toolsGrid.Controls.Add(_btnExitApp, 3, 0);
            toolsGrid.Controls.Add(feedbackHost, 0, 1);

            _txtGuide = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = ThemeTokens.SurfaceBg,
                ForeColor = ThemeTokens.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Tahoma", 8.6f),
                Margin = new Padding(0, 0, 0, 4)
            };

            int linkStart = AuthorCreditText.IndexOf(AuthorName, StringComparison.Ordinal);
            _lnkAuthor = new LinkLabel
            {
                Name = "lnkAuthorFooter",
                Dock = DockStyle.Fill,
                Text = AuthorCreditText,
                RightToLeft = RightToLeft.No,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                BackColor = ThemeTokens.CanvasBg,
                ForeColor = ThemeTokens.TextSecondary,
                LinkColor = ThemeTokens.AccentText,
                VisitedLinkColor = ThemeTokens.AccentText,
                ActiveLinkColor = ThemeTokens.TextPrimary,
                DisabledLinkColor = ThemeTokens.TextMuted,
                LinkBehavior = LinkBehavior.HoverUnderline,
                LinkArea = linkStart >= 0 ? new LinkArea(linkStart, AuthorName.Length) : new LinkArea(0, AuthorCreditText.Length),
                TabStop = true,
                Margin = new Padding(0),
                AccessibleName = AuthorCreditText + " (GitHub)",
                AccessibleDescription = "Opens " + AuthorGithubUrl,
                AccessibleRole = AccessibleRole.Link
            };
            _lnkAuthor.LinkClicked += (s, e) => OpenTrustedExternalUrl(AuthorGithubUrl);
            if (_toolTip == null) _toolTip = new ToolTip { InitialDelay = 350, AutoPopDelay = 5000 };
            _toolTip.SetToolTip(_lnkAuthor, AuthorGithubUrl);

            grid.Controls.Add(prefLayout, 0, 0);
            grid.Controls.Add(toolsGrid, 0, 1);
            grid.Controls.Add(_txtGuide, 0, 2);
            grid.Controls.Add(_lnkAuthor, 0, 3);
            page.Controls.Add(grid);
        }

        private void BuildTrayMenu(string initLang)
        {
            var menu = new ContextMenuStrip { RightToLeft = AppLocalization.IsRtl(initLang) ? RightToLeft.Yes : RightToLeft.No };
            _trayOpenItem = new ToolStripMenuItem("", null, (s, e) => ShowAndFocus());
            menu.Items.Add(_trayOpenItem);
            _trayToggleItem = new ToolStripMenuItem("", null, (s, e) => ToggleMirror());
            menu.Items.Add(_trayToggleItem);

            _traySpeakersMenu = new ToolStripMenuItem("");
            menu.Items.Add(_traySpeakersMenu);

            _trayAnchorMenu = new ToolStripMenuItem("");
            menu.Items.Add(_trayAnchorMenu);

            _trayMetronomeItem = new ToolStripMenuItem("", null, (s, e) => _engine.Calibration.StartMetronome1Hz());
            menu.Items.Add(_trayMetronomeItem);
            _trayChimeItem = new ToolStripMenuItem("", null, (s, e) => _engine.Calibration.StartChimeAll());
            menu.Items.Add(_trayChimeItem);
            _trayWinSoundItem = new ToolStripMenuItem("", null, (s, e) => OpenWindowsSoundSettings());
            menu.Items.Add(_trayWinSoundItem);
            menu.Items.Add(new ToolStripSeparator());
            _trayExitItem = new ToolStripMenuItem("", null, (s, e) => RequestGracefulExit());
            menu.Items.Add(_trayExitItem);

            menu.Opening += (s, e) => PopulateTrayDynamicSubmenus();

            _tray = new NotifyIcon
            {
                Icon = _trayIconActive,
                Text = TruncateTrayText(AppLocalization.T(initLang, "app_window_title")),
                Visible = true,
                ContextMenuStrip = menu
            };
            _tray.DoubleClick += (s, e) => ShowAndFocus();
        }

        private void PopulateTrayDynamicSubmenus()
        {
            DiagnosticSnapshot snap = _engine.GetSnapshot();
            string lang = AppLocalization.NormalizeCode(snap.Language);
            if (_traySpeakersMenu != null)
            {
                _traySpeakersMenu.DropDownItems.Clear();
                if (snap.Devices.Count == 0)
                {
                    _traySpeakersMenu.DropDownItems.Add(new ToolStripMenuItem(AppLocalization.T(lang, "tray_no_speakers")) { Enabled = false });
                }
                else
                {
                    string anchorSuffix = " " + AppLocalization.T(lang, "tray_anchor_tag");
                    for (int i = 0; i < snap.Devices.Count; i++)
                    {
                        AudioDeviceInfo dev = snap.Devices[i];
                        string id = dev.Id;
                        bool nextState = !dev.Enabled;
                        string label = dev.Name + (dev.IsAnchor ? anchorSuffix : "");
                        var item = new ToolStripMenuItem(label)
                        {
                            Checked = dev.Enabled,
                            CheckOnClick = false
                        };
                        item.Click += (s, e) => _engine.SetDeviceEnabled(id, nextState);
                        _traySpeakersMenu.DropDownItems.Add(item);
                    }
                }
            }

            if (_trayAnchorMenu != null)
            {
                _trayAnchorMenu.DropDownItems.Clear();
                var autoItem = new ToolStripMenuItem(AppLocalization.T(lang, "tray_anchor_auto")) { Checked = false };
                autoItem.Click += (s, e) => _engine.UseAutoAnchor();
                _trayAnchorMenu.DropDownItems.Add(autoItem);
                _trayAnchorMenu.DropDownItems.Add(new ToolStripSeparator());

                for (int i = 0; i < snap.Devices.Count; i++)
                {
                    AudioDeviceInfo dev = snap.Devices[i];
                    if (!dev.Enabled) continue;
                    string id = dev.Id;
                    var aItem = new ToolStripMenuItem(dev.Name)
                    {
                        Checked = dev.IsAnchor,
                        CheckOnClick = false
                    };
                    aItem.Click += (s, e) => _engine.SetPreferredAnchor(id);
                    _trayAnchorMenu.DropDownItems.Add(aItem);
                }
            }
        }

        private void QueueRefreshUI()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (System.Threading.Interlocked.Exchange(ref _uiRefreshPending, 1) == 1) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    System.Threading.Interlocked.Exchange(ref _uiRefreshPending, 0);
                    if (!IsDisposed) RefreshUI();
                }));
            }
            catch
            {
                System.Threading.Interlocked.Exchange(ref _uiRefreshPending, 0);
            }
        }

        private void RefreshUI()
        {
            _updatingUi = true;
            try
            {
                DiagnosticSnapshot snap = _engine.GetSnapshot();
                string lang = AppLocalization.NormalizeCode(snap.Language);
                ApplyLanguageIfNeeded(lang);
                UpdateHeaderAndTray(snap, lang);
                UpdateAlertBanner(snap, lang);
                UpdateUnifiedSpeakerCards(snap, lang);
                UpdateCalibrationAndTelemetry(snap, lang);
                UpdateSettingsControls(snap, lang);
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void SelectComboLanguage(string langCode)
        {
            if (_cmbLanguage == null) return;
            string norm = AppLocalization.NormalizeCode(langCode);
            for (int i = 0; i < _cmbLanguage.Items.Count; i++)
            {
                var opt = _cmbLanguage.Items[i] as LanguageOption;
                if (opt != null && string.Equals(opt.Code, norm, StringComparison.OrdinalIgnoreCase))
                {
                    if (_cmbLanguage.SelectedIndex != i)
                        _cmbLanguage.SelectedIndex = i;
                    break;
                }
            }
        }

        private void ApplyLanguageIfNeeded(string lang)
        {
            bool changed = !string.Equals(_appliedLanguage, lang, StringComparison.OrdinalIgnoreCase);
            if (!changed) return;

            _appliedLanguage = lang;
            AppLocalization.CurrentLanguage = lang;
            bool isRtl = AppLocalization.IsRtl(lang);
            RightToLeft rtlVal = isRtl ? RightToLeft.Yes : RightToLeft.No;
            int prevTab = _tabControl != null ? _tabControl.SelectedIndex : 0;

            SuspendLayout();
            try
            {
                Text = AppLocalization.T(lang, "app_window_title");
                if (RightToLeft != rtlVal) RightToLeft = rtlVal;
                if (RightToLeftLayout != isRtl) RightToLeftLayout = isRtl;

                if (_menuStrip != null && _menuStrip.RightToLeft != rtlVal)
                    _menuStrip.RightToLeft = rtlVal;

                if (_tabControl != null && _tabControl.RightToLeftLayout != isRtl)
                    _tabControl.RightToLeftLayout = isRtl;

                if (_lvTelemetry != null)
                {
                    if (_lvTelemetry.RightToLeft != rtlVal) _lvTelemetry.RightToLeft = rtlVal;
                    if (_lvTelemetry.RightToLeftLayout != isRtl) _lvTelemetry.RightToLeftLayout = isRtl;
                }

                if (_tray != null && _tray.ContextMenuStrip != null && _tray.ContextMenuStrip.RightToLeft != rtlVal)
                    _tray.ContextMenuStrip.RightToLeft = rtlVal;

                // Top Menu labels
                _menuControlGroup.Text = AppLocalization.T(lang, "menu_control");
                _menuRescan.Text = AppLocalization.T(lang, "menu_rescan");
                _menuHide.Text = AppLocalization.T(lang, "menu_hide");
                _menuExit.Text = AppLocalization.T(lang, "menu_exit");

                _menuSpeakersGroup.Text = AppLocalization.T(lang, "menu_speakers");
                _menuAllOn.Text = AppLocalization.T(lang, "menu_all_on");
                _menuAllOff.Text = AppLocalization.T(lang, "menu_all_off");
                _menuMasterLink.Text = AppLocalization.T(lang, "menu_master_link");
                _menuAutoAnchor.Text = AppLocalization.T(lang, "menu_auto_anchor");

                _menuSyncGroup.Text = AppLocalization.T(lang, "menu_sync");
                _menuChime.Text = AppLocalization.T(lang, "menu_chime");
                _menuResetDelay.Text = AppLocalization.F(lang, "menu_reset_delay_fmt", AppSettings.DefaultBluetoothSyncDelayMs);
                _menuShowSyncTab.Text = AppLocalization.T(lang, "menu_show_sync_tab");

                _menuToolsGroup.Text = AppLocalization.T(lang, "menu_tools");
                _menuLanguageGroup.Text = AppLocalization.T(lang, "menu_language");
                foreach (var kv in _menuLangItems)
                    kv.Value.Checked = string.Equals(kv.Key, lang, StringComparison.OrdinalIgnoreCase);
                _menuWinSound.Text = AppLocalization.T(lang, "menu_winsound");
                _menuLogs.Text = AppLocalization.T(lang, "menu_logs");
                _menuCopyDiag.Text = AppLocalization.T(lang, "menu_copy_diag");
                _menuGuide.Text = AppLocalization.T(lang, "menu_guide");

                // Header & Tabs
                _peakBar.AccessibleName = AppLocalization.T(lang, "a11y_peak");
                _btnMasterToggle.AccessibleName = AppLocalization.T(lang, "a11y_toggle_mirror");
                _btnQuickChime.Text = AppLocalization.T(lang, "btn_quick_chime");
                _btnQuickChime.AccessibleName = AppLocalization.T(lang, "a11y_quick_chime");
                _btnMinimizeTray.Text = AppLocalization.T(lang, "btn_minimize_tray");
                _btnMinimizeTray.AccessibleName = AppLocalization.T(lang, "a11y_minimize_tray");

                _tabSpeakers.Text = AppLocalization.T(lang, "tab_speakers");
                _tabSync.Text = AppLocalization.T(lang, "tab_sync");
                _tabSettings.Text = AppLocalization.T(lang, "tab_settings");

                // Speakers tab toolbar & empty state
                _chkMasterVolumeLink.Text = AppLocalization.T(lang, "chk_master_link_short");
                _btnRescan.Text = AppLocalization.T(lang, "btn_rescan");
                _btnEnableAll.Text = AppLocalization.T(lang, "btn_all_on");
                _btnDisableAll.Text = AppLocalization.T(lang, "btn_all_off");
                _emptyLbl.Text = AppLocalization.T(lang, "empty_title");
                _emptyBtn.Text = AppLocalization.T(lang, "empty_rescan");

                // Sync & Test tab
                _lblCalHelp.Text = AppLocalization.T(lang, "sync_help");
                _btnCalChimeAll.Text = AppLocalization.T(lang, "sync_btn_chime");
                _btnResetDelays.Text = AppLocalization.F(lang, "sync_btn_reset_fmt", AppSettings.DefaultBluetoothSyncDelayMs);
                _btnAutoAnchor.Text = AppLocalization.T(lang, "sync_btn_auto_anchor");

                _lvTelemetry.AccessibleName = AppLocalization.T(lang, "a11y_telemetry_list");
                _lvTelemetry.Columns[0].Text = AppLocalization.T(lang, "col_name");
                _lvTelemetry.Columns[1].Text = AppLocalization.T(lang, "col_role");
                _lvTelemetry.Columns[2].Text = AppLocalization.T(lang, "col_delay");
                _lvTelemetry.Columns[3].Text = AppLocalization.T(lang, "col_buffer");
                _lvTelemetry.Columns[4].Text = AppLocalization.T(lang, "col_format");
                _lvTelemetry.Columns[5].Text = AppLocalization.T(lang, "col_drift");

                // Settings & Guide tab
                _lblLanguageTitle.Text = AppLocalization.T(lang, "set_lbl_language");
                _chkAutoStart.Text = AppLocalization.T(lang, "set_chk_autostart");
                _chkAutoFollow.Text = AppLocalization.T(lang, "set_chk_autofollow");
                _chkRestoreDefault.Text = AppLocalization.T(lang, "set_chk_restore");
                _chkSettingsMasterVolLink.Text = AppLocalization.T(lang, "set_chk_master_link_long");
                _btnWinSound.Text = AppLocalization.T(lang, "set_btn_winsound");
                _btnOpenLogs.Text = AppLocalization.T(lang, "set_btn_logs");
                _btnCopyDiag.Text = AppLocalization.T(lang, "set_btn_copy_diag");
                _btnExitApp.Text = AppLocalization.T(lang, "set_btn_exit");
                _lblSettingsPath.TextAlign = isRtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
                if (_showingDefaultPathFeedback)
                    SetSettingsFeedback(AppLocalization.T(lang, "set_path_prefix"), AppLog.LogDirectory);
                _txtGuide.RightToLeft = rtlVal;
                _txtGuide.Text = AppLocalization.T(lang, "set_guide_text");

                // Tray static items
                _trayOpenItem.Text = AppLocalization.T(lang, "tray_open");
                _traySpeakersMenu.Text = AppLocalization.T(lang, "tray_speakers");
                _trayAnchorMenu.Text = AppLocalization.T(lang, "tray_anchor");
                _trayChimeItem.Text = AppLocalization.T(lang, "tray_chime");
                _trayWinSoundItem.Text = AppLocalization.T(lang, "tray_winsound");
                _trayExitItem.Text = AppLocalization.T(lang, "tray_exit");

                if (_tabControl != null && prevTab >= 0 && prevTab < _tabControl.TabPages.Count)
                    _tabControl.SelectedIndex = prevTab;
            }
            finally
            {
                ResumeLayout(true);
            }

            ResizeCardsToFit();
            ResizeTelemetryColumns();
        }

        private void UpdateHeaderAndTray(DiagnosticSnapshot snap, string lang)
        {
            string statusText;
            Color statusBg;
            Color statusFg;
            bool iconActive = true;

            switch (snap.State)
            {
                case EngineState.Paused:
                    statusText = snap.EnabledSpeakerCount == 0
                        ? AppLocalization.T(lang, "st_all_off")
                        : AppLocalization.T(lang, "st_paused");
                    statusBg = ThemeTokens.WarningBg;
                    statusFg = ThemeTokens.WarningFg;
                    iconActive = false;
                    break;
                case EngineState.Degraded:
                    statusText = AppLocalization.F(lang, "st_degraded_fmt", snap.ActiveRenderCount);
                    statusBg = ThemeTokens.WarningBg;
                    statusFg = ThemeTokens.WarningFg;
                    break;
                case EngineState.Error:
                    statusText = AppLocalization.T(lang, "st_error");
                    statusBg = ThemeTokens.DangerBg;
                    statusFg = ThemeTokens.DangerFg;
                    iconActive = false;
                    break;
                case EngineState.ActiveSyncing:
                    statusText = snap.ActiveRenderCount > 0
                        ? AppLocalization.F(lang, "st_syncing_fmt", snap.EnabledSpeakerCount)
                        : AppLocalization.T(lang, "st_single_live");
                    statusBg = ThemeTokens.SuccessBg;
                    statusFg = ThemeTokens.SuccessFg;
                    break;
                default:
                    statusText = snap.EnabledSpeakerCount > 1
                        ? AppLocalization.F(lang, "st_ready_multi_fmt", snap.EnabledSpeakerCount)
                        : AppLocalization.T(lang, "st_ready_hint");
                    statusBg = ThemeTokens.SuccessBg;
                    statusFg = ThemeTokens.SuccessFg;
                    break;
            }

            _lblStatusBadge.Text = statusText;
            _lblStatusBadge.BackColor = statusBg;
            _lblStatusBadge.ForeColor = statusFg;

            if (snap.MirrorEnabled)
            {
                _btnMasterToggle.Text = AppLocalization.T(lang, "btn_pause_mirror");
                _btnMasterToggle.BackColor = ThemeTokens.AccentBg;
                _btnMasterToggle.ForeColor = Color.White;
            }
            else
            {
                _btnMasterToggle.Text = AppLocalization.T(lang, "btn_resume_mirror");
                _btnMasterToggle.BackColor = ThemeTokens.SuccessSolidBg;
                _btnMasterToggle.ForeColor = Color.White;
            }

            bool isRtl = AppLocalization.IsRtl(lang);
            _lblSignalDevice.TextAlign = isRtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            if (snap.IsReceivingAudio)
            {
                _lblSignalPrefix.Text = AppLocalization.T(lang, "sig_live");
                _lblSignalDevice.Text = snap.CaptureSourceName;
                _lblSignalPrefix.Parent.BackColor = ThemeTokens.AccentSoftBg;
                _lblSignalPrefix.ForeColor = ThemeTokens.AccentText;
            }
            else
            {
                _lblSignalPrefix.Text = string.IsNullOrEmpty(snap.AnchorName)
                    ? AppLocalization.T(lang, "sig_waiting")
                    : AppLocalization.T(lang, "sig_ready_ref");
                _lblSignalDevice.Text = snap.AnchorName ?? "";
                _lblSignalPrefix.Parent.BackColor = ThemeTokens.SurfaceMutedBg;
                _lblSignalPrefix.ForeColor = ThemeTokens.TextSecondary;
            }

            int peakPct = Math.Max(0, Math.Min(100, (int)Math.Round(snap.PeakLevel * 100f)));
            if (_peakBar.Value != peakPct) _peakBar.Value = peakPct;

            if (_tray != null)
            {
                _tray.Icon = iconActive ? _trayIconActive : _trayIconPaused;
                _tray.Text = TruncateTrayText(iconActive
                    ? AppLocalization.F(lang, "tray_active_fmt", snap.EnabledSpeakerCount)
                    : AppLocalization.T(lang, "tray_paused"));
            }
            if (_trayToggleItem != null)
                _trayToggleItem.Text = AppLocalization.T(lang, snap.MirrorEnabled ? "btn_pause_mirror" : "btn_resume_mirror");
            if (_menuToggleMirror != null)
                _menuToggleMirror.Text = _trayToggleItem != null ? _trayToggleItem.Text : "";
            if (_menuMasterLink != null)
                _menuMasterLink.Checked = snap.MasterVolumeLink;
        }

        private void UpdateAlertBanner(DiagnosticSnapshot snap, string lang)
        {
            if (!string.IsNullOrEmpty(snap.NonAnchorStreamDeviceId) && !snap.AutoFollowAudio)
            {
                _alertActionKind = "follow";
                _alertTargetDeviceId = snap.NonAnchorStreamDeviceId;
                _lblAlertText.Text = AppLocalization.F(lang, "alert_locked_fmt", ThemeTokens.IsolateLtr(snap.NonAnchorStreamDeviceName));
                _btnAlertAction.Text = AppLocalization.T(lang, "alert_btn_follow");
                _alertPanel.BackColor = ThemeTokens.WarningBg;
                _lblAlertText.ForeColor = ThemeTokens.WarningFg;
                _alertPanel.Visible = true;
                return;
            }

            if (snap.LastErrorInfo != null)
            {
                _alertActionKind = "retry";
                _alertTargetDeviceId = "";
                _lblAlertText.Text = snap.LastErrorInfo.TitleFa + ": " + snap.LastErrorInfo.MessageFa + " (" + snap.LastErrorInfo.ActionFa + ")";
                _btnAlertAction.Text = AppLocalization.T(lang, "alert_btn_retry");
                _alertPanel.BackColor = snap.State == EngineState.Error ? ThemeTokens.DangerBg : ThemeTokens.WarningBg;
                _lblAlertText.ForeColor = snap.State == EngineState.Error ? ThemeTokens.DangerFg : ThemeTokens.WarningFg;
                _alertPanel.Visible = true;
                return;
            }

            if (!string.IsNullOrEmpty(snap.AnchorWarningMessage))
            {
                _alertActionKind = "auto_anchor";
                _alertTargetDeviceId = "";
                _lblAlertText.Text = snap.AnchorWarningMessage;
                _btnAlertAction.Text = AppLocalization.T(lang, "alert_btn_auto_anchor");
                _alertPanel.BackColor = ThemeTokens.WarningBg;
                _lblAlertText.ForeColor = ThemeTokens.WarningFg;
                _alertPanel.Visible = true;
                return;
            }

            _alertActionKind = "";
            _alertTargetDeviceId = "";
            _alertPanel.Visible = false;
        }

        private void AlertAction_Click(object sender, EventArgs e)
        {
            if (_alertActionKind == "follow" && !string.IsNullOrEmpty(_alertTargetDeviceId))
                _engine.FollowExternalStreamDevice(_alertTargetDeviceId);
            else if (_alertActionKind == "auto_anchor")
                _engine.UseAutoAnchor();
            else
                _engine.RequestRescanAndRetry();
        }

        private void UpdateUnifiedSpeakerCards(DiagnosticSnapshot snap, string lang)
        {
            _lblSpeakerSummary.Text = AppLocalization.F(lang, "spk_summary_fmt", snap.EnabledSpeakerCount, snap.Devices.Count);
            if (_chkMasterVolumeLink.Checked != snap.MasterVolumeLink)
                _chkMasterVolumeLink.Checked = snap.MasterVolumeLink;

            bool empty = snap.Devices.Count == 0;
            _emptyStatePanel.Visible = empty;
            _cardsFlow.Visible = !empty;

            if (empty)
            {
                foreach (var c in _cardById.Values) c.Dispose();
                _cardById.Clear();
                _cardsFlow.Controls.Clear();
                return;
            }

            var currentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < snap.Devices.Count; i++) currentIds.Add(snap.Devices[i].Id);

            var removed = new List<string>();
            foreach (var id in _cardById.Keys)
            {
                if (!currentIds.Contains(id)) removed.Add(id);
            }
            if (removed.Count > 0)
            {
                _cardsFlow.SuspendLayout();
                for (int i = 0; i < removed.Count; i++)
                {
                    SpeakerCardControl card = _cardById[removed[i]];
                    _cardsFlow.Controls.Remove(card);
                    card.Dispose();
                    _cardById.Remove(removed[i]);
                }
                _cardsFlow.ResumeLayout();
            }

            bool addedAny = false;
            for (int i = 0; i < snap.Devices.Count; i++)
            {
                AudioDeviceInfo dev = snap.Devices[i];
                SpeakerCardControl card;
                if (!_cardById.TryGetValue(dev.Id, out card))
                {
                    card = CreateBoundCard(dev.Id);
                    _cardById[dev.Id] = card;
                    _cardsFlow.Controls.Add(card);
                    addedAny = true;
                }
                card.Bind(dev, lang);
            }
            if (addedAny) ResizeCardsToFit();
        }

        private SpeakerCardControl CreateBoundCard(string deviceId)
        {
            var card = new SpeakerCardControl(deviceId);
            card.EnableToggled += (id, en) => _engine.SetDeviceEnabled(id, en);
            card.SetAnchorRequested += id => _engine.SetPreferredAnchor(id);
            card.VolumeChanged += (id, pct) => _engine.SetDeviceVolume(id, pct);
            card.MuteToggled += (id, m) => _engine.SetDeviceMute(id, m);
            card.DelayChanged += (id, ms) => _engine.SetDeviceDelayMs(id, ms);
            card.SingleTestRequested += id => _engine.Calibration.PlaySingleDevice(id);
            return card;
        }

        private void ResizeCardsToFit()
        {
            if (_cardsFlow == null || _cardsFlow.IsDisposed) return;
            int scrollMargin = _cardsFlow.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth + 8 : 8;
            int w = Math.Max(480, _cardsFlow.ClientSize.Width - scrollMargin - _cardsFlow.Padding.Horizontal);
            foreach (var card in _cardById.Values)
            {
                if (card.Width != w) card.Width = w;
            }
        }

        private void ResizeTelemetryColumns()
        {
            if (_lvTelemetry == null || _lvTelemetry.IsDisposed || _lvTelemetry.Columns.Count < 6) return;
            int w = Math.Max(400, _lvTelemetry.ClientSize.Width - 6);
            int[] pcts = new int[] { 26, 13, 13, 14, 19, 15 };
            for (int i = 0; i < 6; i++)
                _lvTelemetry.Columns[i].Width = Math.Max(55, (w * pcts[i]) / 100);
        }

        private void UpdateCalibrationAndTelemetry(DiagnosticSnapshot snap, string lang)
        {
            CalibrationMode mode = _engine.Calibration != null ? _engine.Calibration.ActiveMode : CalibrationMode.None;
            if (mode == CalibrationMode.Metronome1HzAll)
            {
                _btnCalMetronome.Text = AppLocalization.T(lang, "sync_btn_metro_stop");
                _btnCalMetronome.BackColor = ThemeTokens.DangerBg;
                _btnCalMetronome.ForeColor = ThemeTokens.DangerFg;
                _lblCalStatus.Text = AppLocalization.T(lang, "sync_status_metro");
            }
            else if (mode == CalibrationMode.GentleChimeAll)
            {
                _btnCalMetronome.Text = AppLocalization.T(lang, "sync_btn_metro_start");
                _btnCalMetronome.BackColor = ThemeTokens.AccentBg;
                _btnCalMetronome.ForeColor = Color.White;
                _lblCalStatus.Text = AppLocalization.T(lang, "sync_status_chime");
            }
            else
            {
                _btnCalMetronome.Text = AppLocalization.T(lang, "sync_btn_metro_start");
                _btnCalMetronome.BackColor = ThemeTokens.AccentBg;
                _btnCalMetronome.ForeColor = Color.White;
                _lblCalStatus.Text = AppLocalization.T(lang, "sync_status_ready");
            }

            if (_trayMetronomeItem != null)
                _trayMetronomeItem.Text = AppLocalization.T(lang, mode == CalibrationMode.Metronome1HzAll ? "sync_btn_metro_stop" : "sync_btn_metro_start");
            if (_menuMetronome != null)
                _menuMetronome.Text = _trayMetronomeItem != null ? _trayMetronomeItem.Text : "";

            string unitMs = AppLocalization.T(lang, "unit_ms");
            _lvTelemetry.BeginUpdate();
            _lvTelemetry.Items.Clear();
            for (int i = 0; i < snap.Devices.Count; i++)
            {
                AudioDeviceInfo d = snap.Devices[i];
                var item = new ListViewItem(d.Name);
                string role = d.IsAnchor
                    ? AppLocalization.T(lang, "role_anchor")
                    : (d.IsCaptureSource
                        ? AppLocalization.T(lang, "role_capture_temp")
                        : AppLocalization.T(lang, d.Enabled ? "role_synced" : "role_off"));
                bool noDelayOrRender = d.IsAnchor || d.IsCaptureSource;
                item.SubItems.Add(role);
                item.SubItems.Add((noDelayOrRender ? 0 : d.DelayMs).ToString(CultureInfo.InvariantCulture) + " " + unitMs);
                item.SubItems.Add(d.TargetPaddingMs > 0 ? string.Format(CultureInfo.InvariantCulture, "{0} / {1} ms", d.CurrentPaddingMs, d.TargetPaddingMs) : "-");
                item.SubItems.Add(string.IsNullOrEmpty(d.FormatDescription) ? "-" : d.FormatDescription);
                item.SubItems.Add(noDelayOrRender ? "-" : string.Format(CultureInfo.InvariantCulture, "{0:+0;-0;0} ppm / {1}", d.DriftPpm, d.UnderrunCount));
                _lvTelemetry.Items.Add(item);
            }
            _lvTelemetry.EndUpdate();
        }

        private void UpdateSettingsControls(DiagnosticSnapshot snap, string lang)
        {
            SelectComboLanguage(lang);
            if (_chkAutoFollow.Checked != snap.AutoFollowAudio)
                _chkAutoFollow.Checked = snap.AutoFollowAudio;
            if (_chkRestoreDefault.Checked != snap.RestoreDefaultOnExit)
                _chkRestoreDefault.Checked = snap.RestoreDefaultOnExit;
            if (_chkSettingsMasterVolLink.Checked != snap.MasterVolumeLink)
                _chkSettingsMasterVolLink.Checked = snap.MasterVolumeLink;
        }

        public static bool IsAllowedExternalUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;

            string host = (uri.Host ?? "").Trim().ToLowerInvariant();
            return host == "github.com" || host == "www.github.com" || host == "linkedin.com" || host == "www.linkedin.com";
        }

        private void OpenTrustedExternalUrl(string url)
        {
            if (!IsAllowedExternalUrl(url))
            {
                AppLog.WriteError("Blocked untrusted external URL launch attempt.");
                _showingDefaultPathFeedback = false;
                SetSettingsFeedback(AppLocalization.T("set_open_url_err"), null);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(new Uri(url).AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AppLog.WriteError("Failed to open external URL (" + url + "): " + ex.Message);
                _showingDefaultPathFeedback = false;
                SetSettingsFeedback(AppLocalization.T("set_open_url_err"), null);
            }
        }

        private void OpenWindowsSoundSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo("control.exe", "mmsys.cpl sounds") { UseShellExecute = true });
                }
                catch { }
            }
        }

        private void OpenLogFolder()
        {
            try
            {
                if (!Directory.Exists(AppLog.LogDirectory)) Directory.CreateDirectory(AppLog.LogDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppLog.LogDirectory + "\"") { UseShellExecute = true });
            }
            catch { }
        }

        private void CopyDiagnosticsToClipboard()
        {
            try
            {
                DiagnosticSnapshot snap = _engine.GetSnapshot();
                var sb = new StringBuilder();
                sb.AppendLine("=== Multi-Speaker Sync Diagnostics ===");
                sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                sb.AppendLine("OS: " + Environment.OSVersion + " | 64bit=" + Environment.Is64BitOperatingSystem);
                sb.AppendLine("State: " + snap.State + " | Mirror=" + snap.MirrorEnabled + " | Anchor=" + snap.AnchorName);
                sb.AppendLine("Devices (" + snap.Devices.Count + "):");
                for (int i = 0; i < snap.Devices.Count; i++)
                {
                    AudioDeviceInfo d = snap.Devices[i];
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        " - {0} | Kind={1} | En={2} | Anchor={3} | Cap={4} | Vol={5}% | Mute={6} | Delay={7}ms | Pad={8}/{9}ms | Fmt={10} | Circuit={11}",
                        d.Name, d.Kind, d.Enabled, d.IsAnchor, d.IsCaptureSource, d.VolumePercent, d.IsMuted, d.DelayMs, d.CurrentPaddingMs, d.TargetPaddingMs, d.FormatDescription, d.CircuitState));
                }
                sb.AppendLine("--- Recent Log ---");
                sb.AppendLine(AppLog.ReadTail(30));

                Clipboard.SetText(sb.ToString());
                _showingDefaultPathFeedback = false;
                SetSettingsFeedback(AppLocalization.T("set_diag_copied"), null);
            }
            catch
            {
                _showingDefaultPathFeedback = false;
                SetSettingsFeedback(AppLocalization.T("set_diag_copy_err"), null);
            }
        }

        private void SetSettingsFeedback(string message, string ltrPath)
        {
            if (_lblSettingsFeedback != null)
                _lblSettingsFeedback.Text = message ?? "";
            if (_lblSettingsPath != null)
            {
                bool hasPath = !string.IsNullOrEmpty(ltrPath);
                _lblSettingsPath.Text = hasPath ? ltrPath : "";
                _lblSettingsPath.Visible = hasPath;
            }
        }

        private static string TruncateTrayText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "Multi-Speaker Sync";
            return text.Length <= 63 ? text : text.Substring(0, 63);
        }

        private static Icon CreateTrayBadgeIcon(bool active)
        {
            Size sz = SystemInformation.SmallIconSize;
            int w = Math.Max(16, Math.Min(32, sz.Width));
            int h = Math.Max(16, Math.Min(32, sz.Height));
            using (var bmp = new Bitmap(w, h))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float s = w;
                using (var path = new GraphicsPath())
                {
                    float r = s * 0.24f;
                    float pad = 1f;
                    float box = s - 2f;
                    float d = r * 2f;
                    path.AddArc(pad, pad, d, d, 180, 90);
                    path.AddArc(pad + box - d, pad, d, d, 270, 90);
                    path.AddArc(pad + box - d, pad + box - d, d, d, 0, 90);
                    path.AddArc(pad, pad + box - d, d, d, 90, 90);
                    path.CloseFigure();

                    Color c1 = active ? ThemeTokens.AccentBg : ThemeTokens.TextMuted;
                    Color c2 = active ? ThemeTokens.TextPrimary : Color.FromArgb(51, 65, 85);
                    using (var grad = new LinearGradientBrush(new PointF(0, 0), new PointF(s, s), c1, c2))
                        g.FillPath(grad, path);
                }

                g.FillPolygon(Brushes.White, new PointF[]
                {
                    new PointF(s * 0.16f, s * 0.41f),
                    new PointF(s * 0.25f, s * 0.41f),
                    new PointF(s * 0.37f, s * 0.29f),
                    new PointF(s * 0.37f, s * 0.71f),
                    new PointF(s * 0.25f, s * 0.59f),
                    new PointF(s * 0.16f, s * 0.59f)
                });
                g.FillPolygon(Brushes.White, new PointF[]
                {
                    new PointF(s * 0.84f, s * 0.41f),
                    new PointF(s * 0.75f, s * 0.41f),
                    new PointF(s * 0.63f, s * 0.29f),
                    new PointF(s * 0.63f, s * 0.71f),
                    new PointF(s * 0.75f, s * 0.59f),
                    new PointF(s * 0.84f, s * 0.59f)
                });

                if (active)
                {
                    using (var p = new Pen(Color.White, Math.Max(1.4f, s * 0.08f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(p, s * 0.50f, s * 0.28f, s * 0.50f, s * 0.72f);
                }
                else
                {
                    using (var p = new Pen(Color.FromArgb(254, 202, 202), Math.Max(1.6f, s * 0.09f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(p, s * 0.42f, s * 0.34f, s * 0.58f, s * 0.66f);
                        g.DrawLine(p, s * 0.58f, s * 0.34f, s * 0.42f, s * 0.66f);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                var clone = (Icon)Icon.FromHandle(hIcon).Clone();
                CoreAudioInterop.DestroyIcon(hIcon);
                return clone;
            }
        }

        private static Button MakeButton(string text, Color bg, Color fg)
        {
            var btn = new Button
            {
                Text = text,
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Tahoma", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseCompatibleTextRendering = false
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = ThemeTokens.BorderSubtle;
            return btn;
        }

        private static CheckBox MakeCheckBox(string text)
        {
            return new CheckBox
            {
                AutoSize = true,
                Text = text,
                Font = new Font("Tahoma", 8.8f),
                ForeColor = ThemeTokens.TextPrimary,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 2, 0, 2)
            };
        }
    }
}
