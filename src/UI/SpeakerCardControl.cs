using System;
using System.Drawing;
using System.Windows.Forms;
using MultiSpeakerSync.Domain;

namespace MultiSpeakerSync.UI
{
    public sealed class SpeakerCardControl : UserControl
    {
        private readonly string _deviceId;
        private readonly Label _lblKindBadge;
        private readonly Label _lblName;
        private readonly Label _lblAnchorTag;
        private readonly Button _btnSetAnchor;
        private readonly Button _btnEnableToggle;
        private readonly Button _btnChimeSingle;

        private readonly TrackBar _trkVolume;
        private readonly Label _lblVolCap;
        private readonly Label _lblVolPct;
        private readonly Button _btnMute;

        private readonly TrackBar _trkDelay;
        private readonly Label _lblDelayCap;
        private readonly Button _btnDelayMinus;
        private readonly Button _btnDelayPlus;
        private readonly Label _lblDelayValue;

        private readonly Label _lblStatus;
        private readonly Label _lblTelemetry;

        private bool _updating;
        private AudioDeviceInfo _lastInfo;

        public string DeviceId { get { return _deviceId; } }
        public bool IsDelayEditable { get { return _trkDelay.Enabled && _btnDelayMinus.Enabled && _btnDelayPlus.Enabled; } }
        public string DisplayedDelayText { get { return _lblDelayValue.Text; } }

        public event Action<string, bool> EnableToggled;
        public event Action<string> SetAnchorRequested;
        public event Action<string, int> VolumeChanged;
        public event Action<string, bool> MuteToggled;
        public event Action<string, int> DelayChanged;
        public event Action<string> SingleTestRequested;

        public SpeakerCardControl(string deviceId)
        {
            _deviceId = deviceId;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoSize = false;
            Height = 162;
            Margin = new Padding(0, 0, 0, 10);
            Padding = new Padding(12, 10, 12, 10);
            BorderStyle = BorderStyle.FixedSingle;
            BackColor = ThemeTokens.SurfaceBg;
            ForeColor = ThemeTokens.TextPrimary;
            RightToLeft = AppLocalization.IsRtl(AppLocalization.CurrentLanguage) ? RightToLeft.Yes : RightToLeft.No;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Row 1: Device identity + Anchor role + Single test + ON/OFF toggle
            var rowTop = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 6,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Color.Transparent
            };
            rowTop.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rowTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114)); // Kind badge
            rowTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));  // Device Name
            rowTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134)); // Anchor tag / button
            rowTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 6));
            rowTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));  // Single test
            rowTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106)); // ON/OFF toggle

            _lblKindBadge = new Label
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 4, 4, 4),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Tahoma", 8.2f, FontStyle.Bold),
                BackColor = ThemeTokens.SurfaceMutedBg,
                ForeColor = ThemeTokens.TextSecondary,
                BorderStyle = BorderStyle.FixedSingle
            };

            _lblName = new Label
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 2, 6, 2),
                TextAlign = ContentAlignment.MiddleLeft,
                RightToLeft = RightToLeft.No,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = ThemeTokens.TextPrimary,
                BackColor = Color.Transparent
            };

            var anchorHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(2, 4, 2, 4), BackColor = Color.Transparent };
            _lblAnchorTag = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = AppLocalization.T("card_anchor_tag"),
                Font = new Font("Tahoma", 8.0f, FontStyle.Bold),
                BackColor = ThemeTokens.AccentSoftBg,
                ForeColor = ThemeTokens.AccentText,
                BorderStyle = BorderStyle.FixedSingle,
                Visible = false
            };
            _btnSetAnchor = CreateActionButton(AppLocalization.T("card_btn_set_anchor"), ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg, 126, 30);
            _btnSetAnchor.Dock = DockStyle.Fill;
            _btnSetAnchor.AccessibleName = AppLocalization.T("a11y_set_anchor");
            _btnSetAnchor.Click += (s, e) =>
            {
                Action<string> cb = SetAnchorRequested;
                if (cb != null) cb(_deviceId);
            };
            anchorHost.Controls.Add(_lblAnchorTag);
            anchorHost.Controls.Add(_btnSetAnchor);

            _btnChimeSingle = CreateActionButton(AppLocalization.T("card_btn_single_test"), ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg, 84, 30);
            _btnChimeSingle.Dock = DockStyle.Fill;
            _btnChimeSingle.Margin = new Padding(2, 4, 2, 4);
            _btnChimeSingle.AccessibleName = AppLocalization.T("a11y_single_test");
            _btnChimeSingle.Click += (s, e) =>
            {
                Action<string> cb = SingleTestRequested;
                if (cb != null) cb(_deviceId);
            };

            _btnEnableToggle = CreateActionButton(AppLocalization.T("card_btn_on"), ThemeTokens.SuccessSolidBg, Color.White, 98, 30);
            _btnEnableToggle.Dock = DockStyle.Fill;
            _btnEnableToggle.Margin = new Padding(4, 4, 0, 4);
            _btnEnableToggle.AccessibleName = AppLocalization.T("a11y_enable_toggle");
            _btnEnableToggle.Click += (s, e) =>
            {
                if (_updating || _lastInfo == null) return;
                Action<string, bool> cb = EnableToggled;
                if (cb != null) cb(_deviceId, !_lastInfo.Enabled);
            };

            rowTop.Controls.Add(_lblKindBadge, 0, 0);
            rowTop.Controls.Add(_lblName, 1, 0);
            rowTop.Controls.Add(anchorHost, 2, 0);
            rowTop.Controls.Add(_btnChimeSingle, 4, 0);
            rowTop.Controls.Add(_btnEnableToggle, 5, 0);

            // Row 2: Independent Volume + Mute | Independent Delay + -5/+5 steppers
            var rowControls = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 0),
                Padding = new Padding(0),
                BackColor = Color.Transparent
            };
            rowControls.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rowControls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            rowControls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));

            // Volume sub-panel: RTL caption + Mute on right, LTR [0..100 TrackBar] + [%] on left
            var volPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0, 0, 8, 0),
                BackColor = Color.Transparent
            };
            volPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            volPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86)); // Mute btn
            volPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48)); // Label Vol
            volPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // LTR slider + %

            _btnMute = CreateActionButton(AppLocalization.T("card_btn_mute"), ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg, 80, 32);
            _btnMute.Dock = DockStyle.Fill;
            _btnMute.Margin = new Padding(0, 10, 4, 10);
            _btnMute.AccessibleName = AppLocalization.T("a11y_mute");
            _btnMute.Click += (s, e) =>
            {
                if (_updating || _lastInfo == null) return;
                Action<string, bool> cb = MuteToggled;
                if (cb != null) cb(_deviceId, !_lastInfo.IsMuted);
            };

            _lblVolCap = new Label
            {
                Dock = DockStyle.Fill,
                Text = AppLocalization.T("card_lbl_vol"),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Tahoma", 8.5f),
                ForeColor = ThemeTokens.TextSecondary
            };

            var volLtrBox = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                RightToLeft = RightToLeft.No,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            volLtrBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            volLtrBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            volLtrBox.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));

            _trkVolume = new TrackBar
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 100,
                TickFrequency = 25,
                SmallChange = 2,
                LargeChange = 10,
                AutoSize = false,
                Margin = new Padding(2, 6, 2, 6),
                RightToLeft = RightToLeft.No,
                BackColor = ThemeTokens.SurfaceBg,
                Cursor = Cursors.Hand,
                AccessibleName = AppLocalization.T("a11y_volume")
            };
            _trkVolume.Scroll += (s, e) =>
            {
                if (_updating) return;
                _lblVolPct.Text = _trkVolume.Value + "%";
                Action<string, int> cb = VolumeChanged;
                if (cb != null) cb(_deviceId, _trkVolume.Value);
            };

            _lblVolPct = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Tahoma", 8.5f, FontStyle.Bold),
                ForeColor = ThemeTokens.TextPrimary,
                RightToLeft = RightToLeft.No
            };

            volLtrBox.Controls.Add(_trkVolume, 0, 0);
            volLtrBox.Controls.Add(_lblVolPct, 1, 0);

            volPanel.Controls.Add(_btnMute, 0, 0);
            volPanel.Controls.Add(_lblVolCap, 1, 0);
            volPanel.Controls.Add(volLtrBox, 2, 0);

            // Delay sub-panel: localized caption, explicit LTR [-5][TrackBar][+5][ms] so -5 is near 0 and +5 is near 500
            var delayPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(8, 0, 0, 0),
                BackColor = Color.Transparent
            };
            delayPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            delayPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));  // Label Delay
            delayPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));  // LTR [-5][Slider][+5][ms]

            _lblDelayCap = new Label
            {
                Dock = DockStyle.Fill,
                Text = AppLocalization.T("card_lbl_delay"),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Tahoma", 8.5f),
                ForeColor = ThemeTokens.TextSecondary
            };

            var delayLtrBox = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                RightToLeft = RightToLeft.No,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            delayLtrBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            delayLtrBox.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40)); // -5 on left (toward 0)
            delayLtrBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // TrackBar 0..500
            delayLtrBox.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40)); // +5 on right (toward 500)
            delayLtrBox.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68)); // ms value

            _btnDelayMinus = CreateActionButton("-5", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg, 36, 32);
            _btnDelayMinus.Dock = DockStyle.Fill;
            _btnDelayMinus.Margin = new Padding(2, 10, 2, 10);
            _btnDelayMinus.RightToLeft = RightToLeft.No;
            _btnDelayMinus.AccessibleName = AppLocalization.T("a11y_delay_minus");
            _btnDelayMinus.Click += (s, e) => NudgeDelay(-5);

            _trkDelay = new TrackBar
            {
                Dock = DockStyle.Fill,
                Minimum = AppSettings.MinDelayMs,
                Maximum = AppSettings.MaxDelayMs,
                TickFrequency = 50,
                SmallChange = 5,
                LargeChange = 25,
                AutoSize = false,
                Margin = new Padding(2, 6, 2, 6),
                RightToLeft = RightToLeft.No,
                BackColor = ThemeTokens.SurfaceBg,
                Cursor = Cursors.Hand,
                AccessibleName = AppLocalization.T("a11y_delay")
            };
            _trkDelay.Scroll += (s, e) =>
            {
                if (_updating) return;
                _lblDelayValue.Text = _trkDelay.Value + " ms";
                Action<string, int> cb = DelayChanged;
                if (cb != null) cb(_deviceId, _trkDelay.Value);
            };

            _btnDelayPlus = CreateActionButton("+5", ThemeTokens.NeutralBtnBg, ThemeTokens.NeutralBtnFg, 36, 32);
            _btnDelayPlus.Dock = DockStyle.Fill;
            _btnDelayPlus.Margin = new Padding(2, 10, 2, 10);
            _btnDelayPlus.RightToLeft = RightToLeft.No;
            _btnDelayPlus.AccessibleName = AppLocalization.T("a11y_delay_plus");
            _btnDelayPlus.Click += (s, e) => NudgeDelay(5);

            _lblDelayValue = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Tahoma", 8.5f, FontStyle.Bold),
                ForeColor = ThemeTokens.AccentText,
                RightToLeft = RightToLeft.No
            };

            delayLtrBox.Controls.Add(_btnDelayMinus, 0, 0);
            delayLtrBox.Controls.Add(_trkDelay, 1, 0);
            delayLtrBox.Controls.Add(_btnDelayPlus, 2, 0);
            delayLtrBox.Controls.Add(_lblDelayValue, 3, 0);

            delayPanel.Controls.Add(_lblDelayCap, 0, 0);
            delayPanel.Controls.Add(delayLtrBox, 1, 0);

            rowControls.Controls.Add(volPanel, 0, 0);
            rowControls.Controls.Add(delayPanel, 1, 0);

            // Row 3: Live status & technical audio telemetry
            var rowBottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 2, 0, 0),
                BackColor = Color.Transparent
            };
            rowBottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rowBottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            rowBottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

            _lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Tahoma", 8.2f),
                ForeColor = ThemeTokens.TextSecondary,
                AutoEllipsis = true
            };

            _lblTelemetry = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Tahoma", 8f),
                ForeColor = ThemeTokens.TextMuted,
                RightToLeft = RightToLeft.No,
                AutoEllipsis = true
            };

            rowBottom.Controls.Add(_lblStatus, 0, 0);
            rowBottom.Controls.Add(_lblTelemetry, 1, 0);

            layout.Controls.Add(rowTop, 0, 0);
            layout.Controls.Add(rowControls, 0, 1);
            layout.Controls.Add(rowBottom, 0, 2);
            Controls.Add(layout);
        }

        public void Bind(AudioDeviceInfo info)
        {
            Bind(info, AppLocalization.CurrentLanguage);
        }

        public void Bind(AudioDeviceInfo info, string langCode)
        {
            if (info == null) return;
            _updating = true;
            _lastInfo = info.Clone();
            string lang = AppLocalization.NormalizeCode(langCode);
            RightToLeft expectedRtl = AppLocalization.IsRtl(lang) ? RightToLeft.Yes : RightToLeft.No;
            if (RightToLeft != expectedRtl) RightToLeft = expectedRtl;

            _lblKindBadge.Text = FormatKindBadge(info.Kind, lang);
            _lblName.Text = info.Name;
            _lblAnchorTag.Text = AppLocalization.T(lang, "card_anchor_tag");
            _btnSetAnchor.Text = AppLocalization.T(lang, "card_btn_set_anchor");
            _btnChimeSingle.Text = AppLocalization.T(lang, "card_btn_single_test");
            _lblVolCap.Text = AppLocalization.T(lang, "card_lbl_vol");
            _lblDelayCap.Text = AppLocalization.T(lang, "card_lbl_delay");

            _btnSetAnchor.AccessibleName = AppLocalization.T(lang, "a11y_set_anchor");
            _btnChimeSingle.AccessibleName = AppLocalization.T(lang, "a11y_single_test");
            _btnEnableToggle.AccessibleName = AppLocalization.T(lang, "a11y_enable_toggle");
            _btnMute.AccessibleName = AppLocalization.T(lang, "a11y_mute");
            _trkVolume.AccessibleName = AppLocalization.T(lang, "a11y_volume");
            _btnDelayMinus.AccessibleName = AppLocalization.T(lang, "a11y_delay_minus");
            _trkDelay.AccessibleName = AppLocalization.T(lang, "a11y_delay");
            _btnDelayPlus.AccessibleName = AppLocalization.T(lang, "a11y_delay_plus");

            Color cardBg;
            if (info.IsAnchor)
            {
                cardBg = info.Enabled ? ThemeTokens.SurfaceAnchorBg : ThemeTokens.SurfaceMutedBg;
                _lblAnchorTag.Visible = true;
                _btnSetAnchor.Visible = false;
            }
            else
            {
                cardBg = info.Enabled ? ThemeTokens.SurfaceBg : ThemeTokens.SurfaceMutedBg;
                _lblAnchorTag.Visible = false;
                _btnSetAnchor.Visible = info.Enabled;
            }
            BackColor = cardBg;
            _trkVolume.BackColor = cardBg;
            _trkDelay.BackColor = cardBg;

            if (info.Enabled)
            {
                _btnEnableToggle.Text = AppLocalization.T(lang, "card_btn_on");
                _btnEnableToggle.BackColor = ThemeTokens.SuccessSolidBg;
                _btnEnableToggle.ForeColor = Color.White;
            }
            else
            {
                _btnEnableToggle.Text = AppLocalization.T(lang, "card_btn_off");
                _btnEnableToggle.BackColor = ThemeTokens.NeutralBtnBg;
                _btnEnableToggle.ForeColor = ThemeTokens.NeutralBtnFg;
            }

            int vol = Math.Max(0, Math.Min(100, info.VolumePercent));
            if (_trkVolume.Value != vol) _trkVolume.Value = vol;
            _lblVolPct.Text = vol + "%";

            if (info.IsMuted)
            {
                _btnMute.Text = AppLocalization.T(lang, "card_btn_unmute");
                _btnMute.BackColor = ThemeTokens.WarningBg;
                _btnMute.ForeColor = ThemeTokens.WarningFg;
            }
            else
            {
                _btnMute.Text = AppLocalization.T(lang, "card_btn_mute");
                _btnMute.BackColor = ThemeTokens.NeutralBtnBg;
                _btnMute.ForeColor = ThemeTokens.NeutralBtnFg;
            }

            bool lockDelay = info.IsAnchor || info.IsCaptureSource;
            bool delayEditable = info.Enabled && !lockDelay;
            _trkDelay.Enabled = delayEditable;
            _btnDelayMinus.Enabled = delayEditable;
            _btnDelayPlus.Enabled = delayEditable;
            _trkDelay.Cursor = delayEditable ? Cursors.Hand : Cursors.Default;
            _btnDelayMinus.Cursor = delayEditable ? Cursors.Hand : Cursors.Default;
            _btnDelayPlus.Cursor = delayEditable ? Cursors.Hand : Cursors.Default;

            int dMs = AppSettings.ClampDelay(lockDelay ? 0 : info.DelayMs);
            if (_trkDelay.Value != dMs) _trkDelay.Value = dMs;
            _lblDelayValue.Text = lockDelay ? "0 ms" : (dMs + " ms");

            _lblStatus.Text = info.RuntimeStatus ?? "";
            if (info.CircuitState != TargetCircuitState.Closed && info.Enabled && !info.IsCaptureSource)
                _lblStatus.ForeColor = ThemeTokens.DangerFg;
            else if (info.IsMuted || info.VolumePercent == 0)
                _lblStatus.ForeColor = ThemeTokens.WarningFg;
            else if (info.Enabled)
                _lblStatus.ForeColor = ThemeTokens.SuccessFg;
            else
                _lblStatus.ForeColor = ThemeTokens.TextMuted;

            if (info.IsAnchor && info.IsCaptureSource)
            {
                _lblTelemetry.Text = AppLocalization.T(lang, "card_tel_default_ref");
            }
            else if (info.IsCaptureSource)
            {
                _lblTelemetry.Text = AppLocalization.T(lang, "card_tel_cap_src");
            }
            else if (!string.IsNullOrEmpty(info.FormatDescription))
            {
                string padText = info.TargetPaddingMs > 0
                    ? AppLocalization.F(lang, "card_tel_buf_fmt", info.CurrentPaddingMs, info.TargetPaddingMs)
                    : "";
                _lblTelemetry.Text = info.FormatDescription + padText;
            }
            else
            {
                _lblTelemetry.Text = "";
            }

            _updating = false;
        }

        private void NudgeDelay(int delta)
        {
            if (_updating || _lastInfo == null || _lastInfo.IsAnchor || _lastInfo.IsCaptureSource || !_lastInfo.Enabled) return;
            int next = AppSettings.ClampDelay(_trkDelay.Value + delta);
            _trkDelay.Value = next;
            _lblDelayValue.Text = next + " ms";
            Action<string, int> cb = DelayChanged;
            if (cb != null) cb(_deviceId, next);
        }

        private static string FormatKindBadge(DeviceKind kind, string lang)
        {
            switch (kind)
            {
                case DeviceKind.Bluetooth: return AppLocalization.T(lang, "kind_bt");
                case DeviceKind.WiredHeadphones: return AppLocalization.T(lang, "kind_wired");
                case DeviceKind.InternalSpeaker: return AppLocalization.T(lang, "kind_internal");
                case DeviceKind.UsbAudio: return AppLocalization.T(lang, "kind_usb");
                case DeviceKind.HdmiDisplay: return AppLocalization.T(lang, "kind_hdmi");
                case DeviceKind.VirtualBus: return AppLocalization.T(lang, "kind_virtual");
                default: return AppLocalization.T(lang, "kind_other");
            }
        }

        private static Button CreateActionButton(string text, Color bg, Color fg, int w, int h)
        {
            var btn = new Button
            {
                Text = text,
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Tahoma", 8.3f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseCompatibleTextRendering = false
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = ThemeTokens.BorderSubtle;
            return btn;
        }
    }
}
