# Changelog

## [2.0.0] - 2026-12-06

### Added
- **Unified Speaker Control Surface:** Combined all playback devices (Bluetooth A2DP, laptop internal speakers, wired 3.5mm, USB audio, HDMI displays, Virtual Audio Bus) into a single interactive card list.
- **Multilingual UI & Setup (9 Languages, Default English):** Added live language selector in Settings and in `MultiSpeaker-Setup.exe` supporting English, Persian (`fa`), Arabic (`ar`), Spanish (`es`), French (`fr`), German (`de`), Turkish (`tr`), Russian (`ru`), and Chinese Simplified (`zh`), with dynamic LTR/RTL layout switching.
- **Universal Offline Installer (`MultiSpeaker-Setup.exe`):** Self-extracting `.NET Framework 4` installer with SHA-256 payload verification, Add/Remove Programs registration, Start Menu and Desktop shortcuts, graceful IPC upgrade over running instances, and clean `/PURGE` uninstaller.
- **Custom Multi-Resolution Icon (`assets/app.ico`):** Vector-rendered multi-DPI icon (`16px` through `256px`) embedded into `MultiSpeaker.exe`, `Uninstall.exe`, and `MultiSpeaker-Setup.exe`.
- **1 Hz Metronome Calibration & Same-Path Test Parity:** Calibration chimes and 1 Hz click track traverse the live WASAPI loopback + `DelayRingBuffer` pipeline when active.

### Fixed
- Resolved multi-speaker Bluetooth echo via **Smart Anchor** routing (`VirtualBus -> UserPreferred -> Bluetooth -> Default`) paired with click-free `DelayRingBuffer` (`0..500 ms` per-pair compensation).
- Fixed resampler phase discontinuities across WASAPI packet boundaries with `ContinuousResampler` boundary-frame bridging and closed-loop PI buffer padding regulation (`BufferSyncController`).
- Filtered Bluetooth Hands-Free (`HFP / BTHHFENUM / AG Audio`) endpoints cleanly to prevent low-bandwidth call-profile audio degradation.
- Fixed fresh Windows profile HKCU `Run` registry creation (`CreateSubKey`) and safe secondary `IAudioClient` activation fallback (`TryOpenAudioRenderClient`).
