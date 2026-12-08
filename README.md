<div align="center">
  <img src="docs/images/app_icon.png" alt="Multi-Speaker Sync Icon" width="88" height="88" />
  <h1>Multi-Speaker Sync</h1>
  <p>
    <strong>Play audio simultaneously across Bluetooth headphones, laptop speakers, wired 3.5mm, USB DACs, and HDMI displays on Windows 10 &amp; 11 — without acoustic echo.</strong>
  </p>

  <p>
    <img alt="Platform" src="https://img.shields.io/badge/Windows-10%20%2F%2011-0F766E?style=flat-square" />
    <img alt="Runtime" src="https://img.shields.io/badge/.NET%20Framework-4.x%20(Zero%20Deps)-1E293B?style=flat-square" />
    <img alt="Languages" src="https://img.shields.io/badge/Languages-9%20(EN%20Default%20%2B%20RTL)-0369A1?style=flat-square" />
    <img alt="Tests" src="https://img.shields.io/badge/Tests-39%20Unit%2FUI%20%2B%206%20Installer%20PASS-15803D?style=flat-square" />
    <img alt="License" src="https://img.shields.io/badge/License-MIT-475569?style=flat-square" />
  </p>

  <p>
    <a href="#download--flash-drive-install">Download Installer</a> •
    <a href="#how-synchronization-works">DSP Architecture</a> •
    <a href="#screenshots">Screenshots</a> •
    <a href="#build-from-source">Build from Source</a> •
    <a href="USER_GUIDE.txt">User Guide</a>
  </p>
</div>

---

<div dir="rtl">

<h2>خلاصه پروژه (Persian Overview)</h2>

<p>
  <strong><bdi dir="ltr">Multi-Speaker Sync</bdi></strong> یک نرم‌افزار سبک و متن‌باز برای <bdi dir="ltr">Windows 10 / 11</bdi> است که امکان <strong>پخش هم‌زمان صدای سیستم روی چند اسپیکر و هدفون مختلف</strong> (بلوتوث، سیمی، لپ‌تاپ، <bdi dir="ltr">USB</bdi> و <bdi dir="ltr">HDMI</bdi>) را <strong>بدون اکو و ناهماهنگی</strong> فراهم می‌کند.
</p>

<ul>
  <li><strong>حذف کامل اکوی بلوتوث:</strong> انتخاب هوشمند مرجع (<bdi dir="ltr">Smart Anchor</bdi>)، جبران تأخیر تا ۵۰۰ میلی‌ثانیه و کالیبراسیون <bdi dir="ltr">1 Hz</bdi>.</li>
  <li><strong>کنترل مستقل و پخش پایدار:</strong> ولوم و <bdi dir="ltr">Mute</bdi> جداگانه برای هر اسپیکر و جبران خودکار اختلاف ساعت کارت‌های صدا (<bdi dir="ltr">Clock Drift</bdi>).</li>
  <li><strong>سبک، بدون پیش‌نیاز و قابل حمل با فلش:</strong> نصاب تکی (<bdi dir="ltr">~370 KB</bdi>) روی <bdi dir="ltr">.NET Framework 4</bdi> داخلی ویندوز با ۹ زبان زنده (پیش‌فرض انگلیسی).</li>
</ul>

<p><em>جزئیات فنی، لینک دانلود، نمودار معماری <bdi dir="ltr">DSP</bdi> و راهنمای کامل در ادامه به زبان انگلیسی آمده است.</em></p>

</div>

---

## Why Multi-Speaker Sync?

Windows does not natively play system audio to multiple speakers at the same time — and naive audio splitters fail as soon as Bluetooth enters the mix because Bluetooth A2DP adds **~120–220 ms** of wireless codec and transport latency while laptop or wired 3.5mm speakers play immediately, producing severe double-audio echo.

**Multi-Speaker Sync** solves this cleanly from the ground up in pure C# + Windows Core Audio (WASAPI) COM Interop with zero Python runtime, zero virtual drivers required, and a single lightweight installer (`MultiSpeaker-Setup.exe`).

---

## Download & Flash Drive Install

### Standard Installation (Recommended for Any Laptop)
Download **`MultiSpeaker-Setup.exe`** from the [**Latest GitHub Release**](../../releases/latest) (or GitHub Actions build artifacts).

- **Copy onto a USB flash drive?** Copy **only `MultiSpeaker-Setup.exe`** (~370 KB).
- **No external dependencies:** Built natively for `.NET Framework 4.x`, which is already included on Windows 10 and Windows 11.
- **Safe & Standard Install:** Per-user installation (`asInvoker`, no Admin UAC prompt), SHA-256 payload verification, Start Menu + Desktop shortcuts, Windows Apps & Features uninstaller, and live language selection inside the installer wizard (defaults to English).

### Silent CLI Deployment
```powershell
.\MultiSpeaker-Setup.exe /SILENT /LANG=en /AUTOSTART=1
```
Supported flags: `/SILENT`, `/DIR="C:\Custom\Path"`, `/LANG=en|fa|ar|es|fr|de|tr|ru|zh`, `/DESKTOP=0|1`, `/STARTMENU=0|1`, `/AUTOSTART=0|1`, `/RUN=0|1`.

---

## Core Features

- **Unified Speaker List:** All active outputs (Bluetooth A2DP, Laptop Internal, Wired 3.5mm, USB Audio, HDMI/DisplayPort, Virtual Audio Bus) appear in one unified control list.
- **Smart Anchor Election:** Automatically elects a Virtual Audio Bus or slow Bluetooth output as the Windows Default Reference (`Anchor`) so fast wired/laptop speakers can be delayed cleanly to match wireless latency without echo — and automatically restores your previous Windows default device on exit.
- **Per-Pair Acoustic Delay (`0–500 ms`):** Lock-free `DelayRingBuffer` with 12 ms crossfade ramping on rapid slider adjustments and per `(Anchor -> Target)` pair memory (`170 ms` default when syncing wired outputs with Bluetooth).
- **1 Hz Metronome & Parity Test Pipeline:** Test melodies and 1 Hz calibration ticks play through the exact same WASAPI loopback + delay + resampler path used by browsers and media players, plus `-5 / +5 ms` fine-steppers.
- **Independent Volume, Mute & Link Mode:** Per-speaker Windows endpoint volume + mute controls (`IAudioEndpointVolume`), bidirectional external change sync, and optional **Link Volumes** mode. When all speakers are toggled OFF, active endpoints are safely muted and cleanly unmuted once re-enabled.
- **Bluetooth HFP Filtering & Feedback Guard:** Filters low-quality Bluetooth Hands-Free (`BTHHFENUM / BTHHFPAUDIO / AG Audio`) call profiles and disables Windows `Stereo Mix` Listen feedback loops safely at startup.
- **9 Interface Languages (Default: English):** Switch live in **Settings** or inside **`MultiSpeaker-Setup.exe`**:
  `English` (default), `فارسی (Persian)`, `العربية (Arabic)`, `Español`, `Français`, `Deutsch`, `Türkçe`, `Русский`, `简体中文`. Full dynamic LTR/RTL layout switching is built in.

> [!IMPORTANT]
> **Always Calibrate Precisely on First Use (Best Zero-Delay Output):** Every Bluetooth headphone/speaker model and audio driver introduces a slightly different wireless latency (~120–220 ms). On your first setup with any speaker pair, open **Sync & Test -> Start 1 Hz Tick** and fine-tune with **`-5 / +5 ms`** on your wired/internal speaker card until both beats merge into one crisp sound with zero audible delay or echo. The app saves this exact value automatically per `(Reference -> Speaker)` pair.

---

## Screenshots

| Unified Speakers View (English Default) | Calibration & Telemetry |
| :---: | :---: |
| ![Speakers Tab EN](docs/images/main_en_tab_0.png) | ![Sync Tab EN](docs/images/main_en_tab_1.png) |

| Dual-Speaker Sync Card (BT Reference + Wired Target) | Setup Wizard (Multilingual) |
| :---: | :---: |
| ![Speaker Cards](docs/images/speaker_card_en.png) | ![Setup Wizard EN](docs/images/setup_wizard_en.png) |

<details>
<summary>More screenshots: Settings Tab (EN) &amp; Live RTL Persian Mode (FA)</summary>

| Settings &amp; Language Switcher (EN) | Live RTL Switching (Persian UI) |
| :---: | :---: |
| ![Settings EN](docs/images/main_en_tab_2.png) | ![Persian RTL UI](docs/images/main_fa_tab_0.png) |

</details>

---

## How Synchronization Works

```mermaid
flowchart TD
    A["Media App (Browser / Spotify / VLC)"] --> B["Windows Default Reference (Smart Anchor / Bluetooth)"]
    B --> C["WASAPI Event-Driven Loopback Capture"]
    C --> D["ChannelMatrix (ITU-R BS.775 Downmix / Upmix + NaN Sanitize)"]
    D --> E["DelayRingBuffer (Per-Pair 0..500ms + 12ms Crossfade)"]
    E --> F["ContinuousResampler (Phase-Continuous + Boundary Frame Bridge)"]
    F --> G["BufferSyncController (Closed-Loop PI Padding: 15ms Wired / 55ms BT)"]
    G --> H["AudioOutputQueue -> Secondary Targets (Wired / Laptop / USB / HDMI)"]
```

### Engineering Highlights
1. **No Clicks on Packet Boundaries:** `ContinuousResampler` retains the trailing frame (`_prevFrame`) and fractional phase across irregular WASAPI packet boundaries (including 1-frame bursts and `48 kHz <-> 44.1 kHz` mismatch).
2. **Closed-Loop Clock Drift Compensation:** `BufferSyncController` applies a smooth PI micro-rate ratio (`0.992..1.008`, +/- 1.5 ms deadband) instead of dropping samples when USB/Realtek/Bluetooth hardware clocks drift.
3. **Self-Healing Targets (Circuit Breaker):** Exclusive-mode locks (`0x8889000A`), format fallbacks (`TryOpenAudioRenderClient` reactivating a fresh `IAudioClient` for `AUTOCONVERTPCM Float32`), and cable/Bluetooth disconnects are isolated per target with exponential backoff retry so remaining speakers never cut out.

---

## Project Structure

```text
MultiSpeakerSync/
├── assets/
│   ├── App.config
│   ├── app.ico                 # Multi-resolution icon (16..256px)
│   ├── app.manifest            # PerMonitorV2 DPI + asInvoker trustInfo
│   └── icon_preview.png
├── docs/
│   ├── images/                 # Rendered UI & installer screenshots
│   └── LINKEDIN_POST.md        # Ready-to-publish English & Persian posts
├── scripts/
│   ├── build.ps1               # Compiles EXEs, packs SHA-256 payload, runs tests
│   └── BuildIcon.ps1           # Procedural multi-res ICO/PNG generator
├── src/
│   ├── AssemblyInfoShared.cs
│   ├── Program.cs              # Single-instance IPC, DPI awareness, CLI args
│   ├── Domain/                 # Pure DSP, Sync, SmartAnchor, Settings, Localization
│   ├── Infrastructure/         # WASAPI COM Interop, Engine, Calibration, AutoStart
│   ├── Installer/              # Self-extracting Setup Wizard & clean Uninstaller
│   └── UI/                     # MainForm, SpeakerCardControl, ThemeTokens
├── tests/
│   ├── TestSuite.cs            # 39 unit, COM/WASAPI, DSP & 9-language UI checks
│   └── TestInstaller.ps1       # 6-step installer, IPC upgrade & Defender scan
├── Start_MultiSpeaker.bat
├── Stop_MultiSpeaker.bat
├── USER_GUIDE.txt
├── CHANGELOG.md
├── CONTRIBUTING.md
├── SECURITY.md
└── LICENSE
```

---

## Build from Source

No Visual Studio or `.NET SDK` download is required — the project compiles directly using the `.NET Framework 4` C# compiler shipped with Windows 10/11:

```powershell
# Build MultiSpeaker.exe, Uninstall.exe, MultiSpeaker-Setup.exe + run all 39 tests
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -RunTests

# Verify silent install, IPC live upgrade, Windows Defender scan, clean purge uninstall
powershell -ExecutionPolicy Bypass -File .\tests\TestInstaller.ps1
```

---

## Supported Languages

| Code | Language | Layout | Default |
| :--- | :--- | :---: | :---: |
| `en` | English | LTR | **Yes** |
| `fa` | فارسی (Persian) | RTL | — |
| `ar` | العربية (Arabic) | RTL | — |
| `es` | Español | LTR | — |
| `fr` | Français | LTR | — |
| `de` | Deutsch | LTR | — |
| `tr` | Türkçe | LTR | — |
| `ru` | Русский | LTR | — |
| `zh` | 简体中文 | LTR | — |

---

## Original Author & Creator

**Moein Eshaghian** — Creator & Original Idea Author
- GitHub: [@moein1213](https://github.com/moein1213)
- LinkedIn: [Moein Eshaghian](https://www.linkedin.com/in/%D9%85%D8%B9%DB%8C%D9%86-%D8%A7%D8%B3%D8%AD%D8%A7%D9%82%DB%8C%D8%A7%D9%86-616b9b34a)

---

## License

Released under the [MIT License](LICENSE).
