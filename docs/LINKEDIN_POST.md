# LinkedIn Showcase Post Templates (Multi-Speaker Sync v2.0)

Below are two ready-to-publish LinkedIn posts (English & Persian) along with recommended screenshots to attach from `docs/images/`.

---

## Option 1: English Post (Technical & Portfolio-Focused)

**Headline / Hook:**
I built a zero-dependency Windows utility in pure C# + WASAPI Core Audio to solve one of Windows' oldest audio headaches: playing music across Bluetooth headphones and wired/laptop speakers at the exact same time — with zero echo.

**Body:**
When you mirror audio on Windows, Bluetooth A2DP introduces ~120–220 ms of wireless latency while wired/internal speakers fire instantaneously. The result? Unusable double-audio echo and clock drift over time.

So I engineered **Multi-Speaker Sync v2.0** from scratch targeting built-in `.NET Framework 4` (no Electron bloat, no Python, single ~370 KB offline installer):

- **Smart Anchor + Delay Compensation:** Automatically routes Windows default playback through the slowest device (Bluetooth) and delays faster wired/internal speakers cleanly (`0–500 ms`) using a click-free crossfaded `DelayRingBuffer`.
- **Phase-Continuous Resampling & Clock-Drift Lock:** Implemented a closed-loop PI padding controller (`BufferSyncController`) + boundary-bridging `ContinuousResampler` (`0.992–1.008x` micro-slewing) so hardware clock mismatch never causes pops, glitches, or creeping desync.
- **Pure WASAPI COM Interop & Resilience:** Direct `IAudioClient` / `IAudioEndpointVolume` / `IPolicyConfig` bindings, Bluetooth HFP call-profile filtering (`BTHHFENUM`), per-target Circuit Breakers, and automatic recovery.
- **Unified Interface & 9 Languages:** One unified output list (BT, Wired, Internal, USB, HDMI), 1 Hz live calibration metronome running over the actual capture/render path, and live LTR/RTL language switching (English default + Persian, Arabic, Spanish, French, German, Turkish, Russian, Chinese).
- **Zero-Dependency Installer + Automated Verification:** Built a self-extracting SHA-256-verified installer (`MultiSpeaker-Setup.exe`) backed by 39 automated DSP/COM/UI checks + Windows Defender & silent upgrade/uninstall verification in CI.

Check out the full source code, architecture diagram, and single-file installer on GitHub:
https://github.com/moein1213/MultiSpeakerSync

**Recommended Visuals to Attach (from `docs/images/`):**
1. `docs/images/speaker_card_en.png` (Hero card showing Bluetooth Reference + 170ms Synced Wired Speaker)
2. `docs/images/main_en_tab_0.png` & `docs/images/main_en_tab_1.png`
3. `docs/images/setup_wizard_en.png`

**Hashtags:**
`#DotNet #CSharp #WindowsDev #AudioEngineering #WASAPI #CoreAudio #SystemsProgramming #OpenSource #DSP`

---

## Option 2: Persian Post (معرفی تخصصی پروژه به فارسی)

یکی از محدودیت‌های همیشگی ویندوز این است که به‌صورت پیش‌فرض نمی‌توانید صدا را هم‌زمان روی چند اسپیکر (مثلاً هدفون بلوتوث + اسپیکر لپ‌تاپ یا اسپیکر سیمی) پخش کنید؛ و اگر ابزار ساده‌ای بسازید، تاخیر ذاتی بلوتوث (حدود ۱۷۰ میلی‌ثانیه) باعث اکو و تکرار گوش‌خراش صدا می‌شود.

برای حل ریشه‌ای این موضوع، نسخه دوم **Multi-Speaker Sync** را با زبان C# و ارتباط مستقیم با **WASAPI / CoreAudio COM** در ویندوز پیاده‌سازی کردم (بدون هیچ وابستگی خارجی و فقط با یک فایل نصاب ۳۷۰ کیلوبایتی):

✅ **حذف اکو با Smart Anchor و Delay Ring Buffer:** به‌صورت هوشمند دستگاه کندتر (بلوتوث) مرجع پخش می‌شود و خروجی‌های سیمی/داخلی با بافر حلقوی پیوسته و crossfade دقیق روی هم می‌نشینند.
✅ **کنترل رانش ساعت (Clock Drift Lock):** کنترلر PI حلقه بسته به همراه Resampler پیوسته، تفاوت فرکانس کارت‌های صدا (مثلاً `48kHz` و `44.1kHz`) را بدون تیک و پرش صدا جبران می‌کند.
✅ **تست کالیبراسیون ۱ هرتز هم‌مسیر:** برای تنظیم دقیق تاخیر بدون اکو با دقت ۵ میلی‌ثانیه.
✅ **۹ زبان زنده با تغییر خودکار LTR/RTL:** پیش‌فرض انگلیسی، همراه با فارسی، عربی، اسپانیایی، فرانسوی، آلمانی، ترکی، روسی و چینی؛ هم در برنامه و هم در فایل نصاب.
✅ **نصاب استاندارد و ایزوله برای هر ویندوز ۱۰ و ۱۱:** همراه با بررسی `SHA-256`، میانبرها، حذف تمیز و ۳۹ تست خودکار واحد، درایور و گرافیکی + تست نصاب و اسکن Windows Defender.

کد منبع کامل، مستندات معماری و فایل نصب از گیت‌هاب قابل دریافت است:
https://github.com/moein1213/MultiSpeakerSync

#برنامه_نویسی #سی_شارپ #مهندسی_نرم_افزار #ویندوز #پردازش_صدا #CSharp #Windows #AudioDSP #OpenSource
