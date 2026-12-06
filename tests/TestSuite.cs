using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using MultiSpeakerSync.Domain;
using MultiSpeakerSync.Infrastructure;
using MultiSpeakerSync.Installer;
using MultiSpeakerSync.UI;

namespace MultiSpeakerSync.Tests
{
    internal static class TestSuite
    {
        private static int _passed = 0;
        private static int _failed = 0;

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Console.WriteLine("=== Multi-Speaker Sync v2.0 Automated Verification Suite ===");

            TestChannelMatrix();
            TestContinuousResampler();
            TestDelayRingBuffer();
            TestAudioOutputQueue();
            TestBufferSyncController();
            TestSmartAnchorPolicy();
            TestSettingsStore();
            TestPersianErrors();
            TestLocalizationCoverageAndDefaults();
            TestDeviceClassifierMatrix();
            TestCoreAudioFormatAndCom();
            TestRenderClientFallbackHelper();
            TestCaptureSourceAndBluetoothWarning();
            TestAutoStartFreshRegistryProfile();
            TestLiveEngineLoopbackAndCalibration();
            TestUiGeometryContrastAndScreenshots();

            Console.WriteLine(string.Format("=== SUMMARY: passed={0} failed={1} ===", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Check(bool cond, string name, string detail)
        {
            if (cond)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name + (string.IsNullOrEmpty(detail) ? "" : " (" + detail + ")"));
            }
            else
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : " -> " + detail));
            }
        }

        private static void TestChannelMatrix()
        {
            float[] mono = new float[] { 0.4f, -0.6f, float.NaN };
            float[] st = new float[6];
            ChannelMatrix.Convert(mono, 3, 1, st, 2);
            Check(Math.Abs(st[0] - 0.4f) < 1e-6 && Math.Abs(st[1] - 0.4f) < 1e-6 &&
                  Math.Abs(st[2] + 0.6f) < 1e-6 && st[4] == 0f && st[5] == 0f,
                "ChannelMatrix Mono->Stereo + NaN sanitize", "");

            float[] sur51 = new float[] { 0.0f, 0.0f, 0.8f, 0.5f, 0.4f, 0.2f };
            float[] st2 = new float[2];
            ChannelMatrix.Convert(sur51, 1, 6, st2, 2);
            Check(Math.Abs(st2[0] - 0.60f) < 1e-4 && Math.Abs(st2[1] - 0.50f) < 1e-4,
                "ChannelMatrix 5.1->Stereo ITU-R downmix", string.Format("L={0:F3}, R={1:F3}", st2[0], st2[1]));

            float[] quad = new float[] { 0.0f, 0.0f, 0.4f, 0.8f }; // RL=0.4, RR=0.8
            float[] monoOut = new float[1];
            ChannelMatrix.Convert(quad, 1, 4, monoOut, 1);
            Check(Math.Abs(monoOut[0] - 0.30f) < 1e-4,
                "ChannelMatrix 4ch Quad->Mono preserves rear channels", string.Format("M={0:F3}", monoOut[0]));

            float[] srcSt = new float[] { 0.35f, -0.45f };
            float[] dst51 = new float[6];
            ChannelMatrix.Convert(srcSt, 1, 2, dst51, 6);
            Check(Math.Abs(dst51[0] - 0.35f) < 1e-6 && Math.Abs(dst51[1] + 0.45f) < 1e-6 && dst51[2] == 0f,
                "ChannelMatrix Stereo->5.1 upmix", "");
        }

        private static void TestContinuousResampler()
        {
            var res = new ContinuousResampler(2);
            double ratio = 44100.0 / 48000.0;
            int chunkFrames = 480;
            float[] src = new float[chunkFrames * 2];
            float[] dst = new float[1024 * 2];

            var allOut = new List<float>();
            long globalFrame = 0;
            for (int p = 0; p < 10; p++)
            {
                for (int f = 0; f < chunkFrames; f++)
                {
                    float v = (float)Math.Sin(2.0 * Math.PI * 1000.0 * (globalFrame + f) / 48000.0);
                    src[f * 2] = v;
                    src[f * 2 + 1] = v;
                }
                globalFrame += chunkFrames;
                int outF = res.Process(src, chunkFrames, ratio, dst);
                for (int f = 0; f < outF; f++)
                    allOut.Add(dst[f * 2]);
            }

            float maxJump = 0f;
            for (int i = 1; i < allOut.Count; i++)
                maxJump = Math.Max(maxJump, Math.Abs(allOut[i] - allOut[i - 1]));

            Check(allOut.Count >= 4350 && allOut.Count <= 4430 && maxJump < 0.16f,
                "ContinuousResampler 48k->44.1k phase continuity",
                string.Format("samples={0}, maxStep={1:F4}", allOut.Count, maxJump));

            var res1 = new ContinuousResampler(1);
            float[] one = new float[1];
            float[] dst1 = new float[8];
            int total1 = 0;
            for (int f = 0; f < 100; f++)
            {
                one[0] = (float)Math.Sin(2.0 * Math.PI * 500.0 * f / 48000.0);
                total1 += res1.Process(one, 1, 2.0, dst1);
            }
            Check(total1 >= 196 && total1 <= 202,
                "ContinuousResampler 1-frame packet upsampling", "outFrames=" + total1);
        }

        private static void TestDelayRingBuffer()
        {
            var ring = new DelayRingBuffer(2000, 1);
            ring.Reset(100);
            float[] inp = new float[250];
            float[] outp = new float[250];
            for (int i = 0; i < 250; i++) inp[i] = i + 1;
            ring.WriteAndReadDelayed(inp, outp, 250);

            bool zerosOk = true;
            for (int i = 0; i < 100; i++) if (outp[i] != 0f) zerosOk = false;
            bool delayedOk = Math.Abs(outp[100] - 1f) < 1e-6 && Math.Abs(outp[249] - 150f) < 1e-6;
            Check(zerosOk && delayedOk, "DelayRingBuffer exact offset", string.Format("out[99]={0}, out[100]={1}", outp[99], outp[100]));

            // Rapid scrub test mid-crossfade: delay changes twice while crossfading without discontinuous step.
            ring.Reset(100);
            float[] wave = new float[600];
            for (int i = 0; i < 600; i++) wave[i] = (float)Math.Sin(2.0 * Math.PI * 200.0 * i / 48000.0);
            float[] outW = new float[300];
            ring.WriteAndReadDelayed(wave, outW, 300);

            ring.SetDelayFrames(200, 100);
            float[] chunkA = new float[40];
            float[] outA = new float[40];
            for (int i = 0; i < 40; i++) chunkA[i] = (float)Math.Sin(2.0 * Math.PI * 200.0 * (300 + i) / 48000.0);
            ring.WriteAndReadDelayed(chunkA, outA, 40);

            ring.SetDelayFrames(240, 100); // scrub mid-crossfade
            float[] chunkB = new float[220];
            float[] outB = new float[220];
            for (int i = 0; i < 220; i++) chunkB[i] = (float)Math.Sin(2.0 * Math.PI * 200.0 * (340 + i) / 48000.0);
            ring.WriteAndReadDelayed(chunkB, outB, 220);

            float boundaryStep = Math.Abs(outB[0] - outA[39]);
            Check(ring.CurrentDelayFrames == 240 && boundaryStep < 0.08f,
                "DelayRingBuffer rapid-scrub queued crossfade continuity",
                string.Format("boundaryStep={0:F4}", boundaryStep));
        }

        private static void TestAudioOutputQueue()
        {
            var q = new AudioOutputQueue(500, 2);
            float[] in1 = new float[300 * 2];
            for (int i = 0; i < in1.Length; i++) in1[i] = i + 1;
            q.Enqueue(in1, 300);

            float[] out1 = new float[120 * 2];
            int d1 = q.Dequeue(out1, 120);

            // Second enqueue wraps circular tail across capacity boundary
            float[] in2 = new float[250 * 2];
            for (int i = 0; i < in2.Length; i++) in2[i] = 10000 + i;
            q.Enqueue(in2, 250);

            float[] out2 = new float[430 * 2];
            int d2 = q.Dequeue(out2, 430);

            bool ok = d1 == 120 && d2 == 430 && q.BufferedFrames == 0 &&
                      Math.Abs(out1[0] - 1f) < 1e-6 &&
                      Math.Abs(out2[0] - (120 * 2 + 1)) < 1e-6 &&
                      Math.Abs(out2[180 * 2] - 10000f) < 1e-6;
            Check(ok, "AudioOutputQueue circular wrap-around zero-drop FIFO", string.Format("d1={0}, d2={1}", d1, d2));
        }

        private static void TestBufferSyncController()
        {
            var ctrl = new BufferSyncController(false, 48000, 7680); // 160ms buffer, wired default 15ms
            double lowRate = ctrl.Step(200, true, true, 0, 100);
            double highRate = ctrl.Step(3000, true, true, 0, 200);
            Check(ctrl.TargetPaddingMs == 15 && lowRate > 1.0 && highRate < 1.0,
                "BufferSyncController wired 15ms setpoint & PI polarity", string.Format("low={0:F5}, high={1:F5}", lowRate, highRate));

            int initTarget = ctrl.TargetPaddingMs;
            ctrl.Step(0, true, true, 0, 3000);
            Check(ctrl.UnderrunCount == 1 && ctrl.TargetPaddingMs > initTarget,
                "BufferSyncController underrun auto-stepup", initTarget + "ms -> " + ctrl.TargetPaddingMs + "ms");

            ctrl.AdaptToPacketMs(40);
            Check(ctrl.TargetPaddingMs >= 46 && !ctrl.ShouldTrimExcessInput((uint)ctrl.TargetPaddingFrames),
                "BufferSyncController packet-cadence adaptation + burst guard", "adapted=" + ctrl.TargetPaddingMs + "ms");
        }

        private static void TestSmartAnchorPolicy()
        {
            var wired = new AudioDeviceInfo { Id = "W1", Name = "Speakers", Kind = DeviceKind.InternalSpeaker, Enabled = true, IsBluetooth = false };
            var bt1 = new AudioDeviceInfo { Id = "B1", Name = "AirPods", Kind = DeviceKind.Bluetooth, Enabled = true, IsBluetooth = true };
            var bt2 = new AudioDeviceInfo { Id = "B2", Name = "Q8", Kind = DeviceKind.Bluetooth, Enabled = true, IsBluetooth = true };
            var virt = new AudioDeviceInfo { Id = "V1", Name = "VB-Audio", Kind = DeviceKind.VirtualBus, Enabled = true, IsVirtual = true };

            var list = new List<AudioDeviceInfo> { wired, bt1, bt2 };
            AnchorElectionResult resAuto = SmartAnchorPolicy.Elect(list, "", "W1");
            Check(resAuto.AnchorId == "B1", "SmartAnchor auto elects Bluetooth over Wired", resAuto.Reason);

            AnchorElectionResult resPref = SmartAnchorPolicy.Elect(list, "B2", "W1");
            Check(resPref.AnchorId == "B2" && !resPref.IsAutomatic, "SmartAnchor honors PreferredAnchor", resPref.Reason);

            var listVirt = new List<AudioDeviceInfo> { wired, bt1, virt };
            AnchorElectionResult resVirt = SmartAnchorPolicy.Elect(listVirt, "B1", "W1");
            Check(resVirt.AnchorId == "V1", "SmartAnchor prioritizes VirtualBus", resVirt.Reason);

            var cfg = new AppSettings();
            int defDelay = SmartAnchorPolicy.ResolveEffectiveDelayMs(bt1, wired, cfg);
            int selfDelay = SmartAnchorPolicy.ResolveEffectiveDelayMs(bt1, bt1, cfg);
            cfg.PairDelaysMs[AppSettings.BuildPairKey("B1", "W1")] = 215;
            int customDelay = SmartAnchorPolicy.ResolveEffectiveDelayMs(bt1, wired, cfg);
            int otherAnchorDelay = SmartAnchorPolicy.ResolveEffectiveDelayMs(bt2, wired, cfg);
            Check(defDelay == 170 && selfDelay == 0 && customDelay == 215 && otherAnchorDelay == 170,
                "SmartAnchor per-pair delay isolation", string.Format("def={0} self={1} custom={2} other={3}", defDelay, selfDelay, customDelay, otherAnchorDelay));
        }

        private static void TestSettingsStore()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "MultiSpeakerTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string path = Path.Combine(tmpDir, "settings.json");
                var store = new SettingsStore(path);
                var s = new AppSettings
                {
                    MirrorEnabled = false,
                    MasterVolumeLink = true,
                    PreferredAnchorId = "DEV_A"
                };
                s.DeviceEnabled["DEV_A"] = true;
                s.DeviceEnabled["DEV_B"] = false;
                s.PairDelaysMs["DEV_A->DEV_B"] = 9999;

                Check(store.Save(s), "SettingsStore atomic save", "");
                AppSettings loaded = store.Load();
                Check(loaded.MirrorEnabled == false && loaded.MasterVolumeLink == true &&
                      loaded.PairDelaysMs["DEV_A->DEV_B"] == 500 && loaded.DeviceEnabled["DEV_B"] == false,
                    "SettingsStore reload + delay clamp", "");

                s.PairDelaysMs["DEV_A->DEV_B"] = 185;
                store.Save(s);
                File.WriteAllText(path, "{corrupt json");
                AppSettings recovered = store.Load();
                Check(recovered != null && recovered.SchemaVersion == AppSettings.CurrentSchemaVersion,
                    "SettingsStore corrupt recovery via backup", "");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void TestPersianErrors()
        {
            int[] codes = new int[] {
                unchecked((int)0x88890004),
                unchecked((int)0x8889000A),
                unchecked((int)0x88890008),
                unchecked((int)0x88890010),
                unchecked((int)0x88890019),
                unchecked((int)0x80070005),
                unchecked((int)0x80070490),
                unchecked((int)0x80004005)
            };
            bool allOk = true;
            for (int i = 0; i < codes.Length; i++)
            {
                ErrorInfo e = PersianErrors.FromHResult(codes[i], "Test", "Speakers");
                if (string.IsNullOrEmpty(e.TitleFa) || string.IsNullOrEmpty(e.MessageFa) || string.IsNullOrEmpty(e.ActionFa) || string.IsNullOrEmpty(e.TraceId))
                    allOk = false;
                if (e.MessageFa.IndexOf('\u2066') >= 0 || e.MessageFa.IndexOf('\u2069') >= 0)
                    allOk = false;
            }
            Check(allOk, "PersianErrors HRESULT taxonomy (no GDI box isolates)", codes.Length + " HRESULTs mapped");
        }

        private static void TestLocalizationCoverageAndDefaults()
        {
            IList<LanguageOption> langs = AppLocalization.SupportedLanguages;
            bool allComplete = langs.Count == 9;
            string detail = "";
            for (int i = 0; i < langs.Count; i++)
            {
                string missing;
                if (!AppLocalization.HasCompleteCoverage(langs[i].Code, out missing))
                {
                    allComplete = false;
                    detail = langs[i].Code + " missing=" + missing;
                    break;
                }
            }
            bool defaultsOk =
                AppLocalization.DefaultLanguage == "en" &&
                AppLocalization.NormalizeCode("unknown_xyz") == "en" &&
                !AppLocalization.IsRtl("en") &&
                AppLocalization.IsRtl("fa") &&
                AppLocalization.IsRtl("ar");

            string[] uiKeys = new string[] {
                "menu_sync", "menu_tools", "menu_guide", "tab_speakers", "tab_sync",
                "tab_settings", "spk_summary_fmt", "set_btn_logs", "set_path_prefix",
                "setup_banner_sub_fmt", "setup_chk_startmenu", "rt_conn_ready"
            };
            bool noAmpersandGlitch = true;
            for (int li = 0; li < langs.Count; li++)
            {
                for (int ki = 0; ki < uiKeys.Length; ki++)
                {
                    if (AppLocalization.T(langs[li].Code, uiKeys[ki]).IndexOf('&') >= 0)
                        noAmpersandGlitch = false;
                }
            }

            string tmp = Path.Combine(Path.GetTempPath(), "MultiSpeakerLangTest_" + Guid.NewGuid().ToString("N") + ".json");
            var st = new SettingsStore(tmp);
            AppSettings fresh = st.Load();
            bool freshEn = fresh.Language == "en";
            fresh.Language = "de";
            st.Save(fresh);
            bool savedDe = st.Load().Language == "de";
            try { File.Delete(tmp); } catch { }

            Check(allComplete && defaultsOk && noAmpersandGlitch && freshEn && savedDe,
                "AppLocalization 9-language completeness & English default persistence",
                allComplete ? ("langs=" + langs.Count + ", noAmpGlitch=" + noAmpersandGlitch + ", fresh=" + fresh.Language) : detail);
        }

        private static void TestDeviceClassifierMatrix()
        {
            var hfp = DeviceClassifier.ClassifyFromProperties("Headset (AirPods Pro Hands-Free)", "BTHHFENUM", "{1}.BTHHFENUM\\BTHHFPAUDIO\\123", 5);
            var hfpByUuid = DeviceClassifier.ClassifyFromProperties("Headset Earphone", "MMDEV", "0000111E-0000", 5);
            var usbHeadset = DeviceClassifier.ClassifyFromProperties("HyperX Cloud II", "USB", "USB\\VID_0951", 5);
            var btA2dp = DeviceClassifier.ClassifyFromProperties("Headphones (Q8)", "BTHENUM", "{1}.BTHENUM\\{0000110B-0000}", 3);
            var btIntel = DeviceClassifier.ClassifyFromProperties("Headphones (Buds)", "INTELAUDIO", "INTELAUDIO\\LINKTYPE_03", 3);
            var wired = DeviceClassifier.ClassifyFromProperties("Headphones (Realtek)", "INTELAUDIO", "INTELAUDIO\\FUNC_01", 3);
            var vb = DeviceClassifier.ClassifyFromProperties("CABLE Input (VB-Audio Virtual Cable)", "Root", "VBAudio", 1);

            Check(hfp.IsFilteredHandsFree && hfpByUuid.IsFilteredHandsFree, "DeviceClassifier filters Bluetooth HFP/AG", "");
            Check(!usbHeadset.IsFilteredHandsFree && usbHeadset.Kind == DeviceKind.UsbAudio, "DeviceClassifier keeps wired USB headsets", "");
            Check(btA2dp.IsBluetooth && !btA2dp.IsFilteredHandsFree && btIntel.IsBluetooth, "DeviceClassifier classifies BTHENUM + LINKTYPE_03 BT", "");
            Check(!wired.IsBluetooth && wired.Kind == DeviceKind.WiredHeadphones, "DeviceClassifier classifies wired 3.5mm", "");
            Check(vb.IsVirtual && vb.Kind == DeviceKind.VirtualBus, "DeviceClassifier classifies Virtual Audio Bus", "");
        }

        private static void TestCoreAudioFormatAndCom()
        {
            IntPtr pF = CoreAudioInterop.AllocStandardFloat32Format(48000, 2);
            AudioFormatInfo af = CoreAudioInterop.ParseWaveFormat(pF);
            Marshal.FreeCoTaskMem(pF);
            Check(af.SampleRate == 48000 && af.Channels == 2 && af.Kind == SampleFormatKind.Float32,
                "CoreAudioInterop WaveFormat Float32 parse", af.Describe());

            SampleFormatKind[] kinds = new SampleFormatKind[] {
                SampleFormatKind.Float32, SampleFormatKind.Pcm16, SampleFormatKind.Pcm24,
                SampleFormatKind.Pcm24In32, SampleFormatKind.Pcm32
            };
            float[] orig = new float[] { 0f, 0.5f, -0.5f, 0.25f, -0.75f, 0.9f };
            bool roundtripOk = true;
            for (int k = 0; k < kinds.Length; k++)
            {
                int bits = kinds[k] == SampleFormatKind.Pcm16 ? 16 : (kinds[k] == SampleFormatKind.Pcm24 ? 24 : 32);
                var fmt = new AudioFormatInfo
                {
                    SampleRate = 48000, Channels = 2, BitsPerSample = bits,
                    ValidBitsPerSample = kinds[k] == SampleFormatKind.Pcm24In32 ? 24 : bits,
                    BlockAlign = (bits / 8) * 2, Kind = kinds[k]
                };
                IntPtr mem = Marshal.AllocHGlobal(orig.Length * 4);
                CoreAudioInterop.EncodeFloatToBuffer(orig, 3, 2, fmt, mem);
                float[] back = new float[orig.Length];
                CoreAudioInterop.DecodeSamplesToFloat(mem, back, 3, fmt);
                Marshal.FreeHGlobal(mem);
                for (int i = 0; i < orig.Length; i++)
                    if (Math.Abs(orig[i] - back[i]) > 0.001) roundtripOk = false;
            }
            Check(roundtripOk, "CoreAudioInterop Encode/Decode all 5 formats", "");

            var en = (CoreAudioInterop.IMMDeviceEnumerator)(new CoreAudioInterop.MMDeviceEnumerator());
            var nc = new DeviceNotificationClient(() => { });
            int hrReg = en.RegisterEndpointNotificationCallback(nc);
            int hrUnreg = en.UnregisterEndpointNotificationCallback(nc);
            object p1 = new CoreAudioInterop.PolicyConfigClient();
            object p2 = new CoreAudioInterop.PolicyConfigVistaClient();
            bool policyOk = (p1 is CoreAudioInterop.IPolicyConfig) && (p2 is CoreAudioInterop.IPolicyConfigVista);
            Marshal.ReleaseComObject(p2);
            Marshal.ReleaseComObject(p1);
            Marshal.ReleaseComObject(en);
            Check(hrReg == 0 && hrUnreg == 0 && policyOk, "COM IMMNotificationClient + IPolicyConfig/Vista", "");
        }

        private static void TestRenderClientFallbackHelper()
        {
            int chimeDur = CalibrationPlayer.ResolveDurationMs(CalibrationMode.GentleChimeAll);
            int metroDur = CalibrationPlayer.ResolveDurationMs(CalibrationMode.Metronome1HzAll);
            Check(chimeDur == 2100 && metroDur == 45000,
                "CalibrationPlayer duration budget (no tail truncation on 500ms delay)",
                string.Format("chime={0}ms, metro={1}ms", chimeDur, metroDur));

            var dev1 = new MockImmDevice(false);
            var fbFmt = new AudioFormatInfo { SampleRate = 48000, Channels = 2, BitsPerSample = 32, BlockAlign = 8, Kind = SampleFormatKind.Float32 };
            CoreAudioInterop.IAudioClient ac1;
            CoreAudioInterop.IAudioRenderClient rc1;
            AudioFormatInfo chosen1;
            uint buf1;
            int hr1;
            string stage1;

            bool ok1 = CoreAudioInterop.TryOpenAudioRenderClient(dev1, 1400000, fbFmt, true, out ac1, out rc1, out chosen1, out buf1, out hr1, out stage1);
            uint expectedFlags = CoreAudioInterop.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | CoreAudioInterop.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
            bool freshActivated = dev1.ActivateCount == 2 && dev1.FirstClient != null && !dev1.FirstClient.DoubleInitViolation &&
                                  dev1.SecondClient != null && object.ReferenceEquals(ac1, dev1.SecondClient);
            bool fmtUpdated = chosen1.Kind == SampleFormatKind.Float32 && chosen1.SampleRate == 44100 && chosen1.Channels == 2 &&
                              dev1.SecondClient != null && dev1.SecondClient.LastStreamFlags == expectedFlags;
            Check(ok1 && freshActivated && fmtUpdated && rc1 != null && buf1 == 6174,
                "CoreAudioInterop TryOpenAudioRenderClient activates fresh IAudioClient & updates Float32 format",
                string.Format("ok={0}, activates={1}, doubleInit={2}, fmt={3}", ok1, dev1.ActivateCount, dev1.FirstClient != null && dev1.FirstClient.DoubleInitViolation, chosen1.Describe()));

            var dev2 = new MockImmDevice(true);
            CoreAudioInterop.IAudioClient ac2;
            CoreAudioInterop.IAudioRenderClient rc2;
            AudioFormatInfo chosen2;
            uint buf2;
            int hr2;
            string stage2;
            bool ok2 = CoreAudioInterop.TryOpenAudioRenderClient(dev2, 1600000, fbFmt, false, out ac2, out rc2, out chosen2, out buf2, out hr2, out stage2);
            Check(ok2 && dev2.ActivateCount == 2 && chosen2.Kind == SampleFormatKind.Float32 && chosen2.SampleRate == 48000 && chosen2.Channels == 2,
                "CoreAudioInterop TryOpenAudioRenderClient fallback when GetMixFormat fails",
                string.Format("ok={0}, fmt={1}", ok2, chosen2.Describe()));
        }

        private static void TestCaptureSourceAndBluetoothWarning()
        {
            var btAnchor = new AudioDeviceInfo { Id = "B1", Name = "AirPods Pro", IsBluetooth = true, Enabled = true };
            var wiredCap = new AudioDeviceInfo { Id = "W1", Name = "Speakers (Realtek)", IsBluetooth = false, IsVirtual = false, Enabled = true };
            var virtAnchor = new AudioDeviceInfo { Id = "V1", Name = "VB-Audio", IsVirtual = true, Enabled = true };

            string warnWiredAnchor = SmartAnchorPolicy.BuildBluetoothSyncWarning(true, true, wiredCap, wiredCap);
            string warnBtOk = SmartAnchorPolicy.BuildBluetoothSyncWarning(true, true, btAnchor, btAnchor);
            string warnTempCap = SmartAnchorPolicy.BuildBluetoothSyncWarning(true, true, btAnchor, wiredCap);
            string warnVirtOk = SmartAnchorPolicy.BuildBluetoothSyncWarning(true, true, virtAnchor, virtAnchor);

            bool warnsOk = !string.IsNullOrEmpty(warnWiredAnchor) &&
                           string.IsNullOrEmpty(warnBtOk) &&
                           !string.IsNullOrEmpty(warnTempCap) &&
                           warnTempCap.IndexOf("Speakers (Realtek)", StringComparison.Ordinal) >= 0 &&
                           warnTempCap.IndexOf('\u2066') < 0 &&
                           string.IsNullOrEmpty(warnVirtOk);
            Check(warnsOk, "SmartAnchorPolicy warns when temporary CaptureSource is non-Bluetooth", "");

            using (var host = new Form { Size = new Size(780, 240), RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
            {
                var card = new SpeakerCardControl("SIM_CAP") { Dock = DockStyle.Top };
                host.Controls.Add(card);
                bool delayEventFired = false;
                card.DelayChanged += (id, ms) => { delayEventFired = true; };

                card.Bind(new AudioDeviceInfo
                {
                    Id = "SIM_CAP",
                    Name = "Speakers (Realtek)",
                    Kind = DeviceKind.InternalSpeaker,
                    IsBluetooth = false,
                    Enabled = true,
                    IsAnchor = false,
                    IsCaptureSource = true,
                    VolumePercent = 75,
                    DelayMs = 170,
                    RuntimeStatus = "مرجع پخش (در حال دریافت زنده)"
                });
                host.Show();
                Application.DoEvents();

                bool lockedState = !card.IsDelayEditable && card.DisplayedDelayText == "0 ms";
                List<Button> stepBtns = CollectDelayButtons(card);
                bool buttonsDisabled = stepBtns.Count == 2 && !stepBtns[0].Enabled && !stepBtns[1].Enabled;
                for (int i = 0; i < stepBtns.Count; i++) stepBtns[i].PerformClick();

                card.Bind(new AudioDeviceInfo
                {
                    Id = "SIM_CAP",
                    Name = "Speakers (Realtek)",
                    Kind = DeviceKind.InternalSpeaker,
                    IsBluetooth = false,
                    Enabled = true,
                    IsAnchor = false,
                    IsCaptureSource = false,
                    VolumePercent = 75,
                    DelayMs = 170,
                    RuntimeStatus = "در حال پخش هم‌زمان"
                });
                Application.DoEvents();
                bool unlockedAfter = card.IsDelayEditable && card.DisplayedDelayText == "170 ms";

                Check(lockedState && buttonsDisabled && !delayEventFired && unlockedAfter,
                    "SpeakerCardControl locks delay slider & steppers when IsCaptureSource=true and IsAnchor=false",
                    string.Format("locked={0}, btnsDisabled={1}, fired={2}, unlocked={3}", lockedState, buttonsDisabled, delayEventFired, unlockedAfter));
            }
        }

        private static void TestAutoStartFreshRegistryProfile()
        {
            string testSubKey = @"Software\MultiSpeakerSyncTest_" + Guid.NewGuid().ToString("N");
            try
            {
                bool before = AutoStartService.IsEnabled(testSubKey);
                AutoStartService.SetEnabled(true, @"C:\Program Files\MultiSpeakerSync\MultiSpeaker.exe", testSubKey);
                bool afterEnable = AutoStartService.IsEnabled(testSubKey);
                AutoStartService.SetEnabled(false, "", testSubKey);
                bool afterDisable = AutoStartService.IsEnabled(testSubKey);

                Check(!before && afterEnable && !afterDisable,
                    "AutoStartService creates missing HKCU Run subkey on fresh Windows profile",
                    string.Format("before={0}, enabled={1}, disabled={2}", before, afterEnable, afterDisable));
            }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(testSubKey, false); } catch { }
            }
        }

        private static List<Button> CollectDelayButtons(Control root)
        {
            var found = new List<Button>();
            foreach (Control c in root.Controls)
            {
                var btn = c as Button;
                if (btn != null && (btn.Text == "-5" || btn.Text == "+5"))
                    found.Add(btn);
                if (c.Controls.Count > 0)
                    found.AddRange(CollectDelayButtons(c));
            }
            return found;
        }

        private sealed class MockImmDevice : CoreAudioInterop.IMMDevice
        {
            private readonly bool _failMixFormat;
            public int ActivateCount { get; private set; }
            public MockAudioClient FirstClient { get; private set; }
            public MockAudioClient SecondClient { get; private set; }

            public MockImmDevice(bool failMixFormat)
            {
                _failMixFormat = failMixFormat;
            }

            public int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, out object ppInterface)
            {
                ActivateCount++;
                if (ActivateCount == 1)
                {
                    FirstClient = new MockAudioClient(true, _failMixFormat);
                    ppInterface = FirstClient;
                    return 0;
                }
                SecondClient = new MockAudioClient(false, _failMixFormat);
                ppInterface = SecondClient;
                return 0;
            }

            public int OpenPropertyStore(int stgmAccess, out CoreAudioInterop.IPropertyStore ppProperties)
            {
                ppProperties = null;
                return unchecked((int)0x80004001);
            }

            public int GetId(out string ppstrId)
            {
                ppstrId = "MOCK_DEV";
                return 0;
            }

            public int GetState(out int pdwState)
            {
                pdwState = CoreAudioInterop.DEVICE_STATE_ACTIVE;
                return 0;
            }
        }

        private sealed class MockAudioClient : CoreAudioInterop.IAudioClient
        {
            private readonly bool _failPrimaryInit;
            private readonly bool _failMixFormat;
            private int _initCalls;
            public bool DoubleInitViolation { get; private set; }
            public uint LastStreamFlags { get; private set; }

            public MockAudioClient(bool failPrimaryInit, bool failMixFormat)
            {
                _failPrimaryInit = failPrimaryInit;
                _failMixFormat = failMixFormat;
            }

            public int Initialize(int ShareMode, uint StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid)
            {
                _initCalls++;
                if (_initCalls > 1)
                {
                    DoubleInitViolation = true;
                    return unchecked((int)0x8000FFFF);
                }
                LastStreamFlags = StreamFlags;
                if (_failPrimaryInit)
                    return unchecked((int)0x88890008);

                uint expected = CoreAudioInterop.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | CoreAudioInterop.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
                AudioFormatInfo fmt = CoreAudioInterop.ParseWaveFormat(pFormat);
                if (StreamFlags != expected || fmt.Kind != SampleFormatKind.Float32)
                    return unchecked((int)0x88890008);
                return 0;
            }

            public int GetBufferSize(out uint pNumBufferFrames)
            {
                pNumBufferFrames = 6174;
                return 0;
            }

            public int GetStreamLatency(out long phnsLatency) { phnsLatency = 0; return 0; }
            public int GetCurrentPadding(out uint pNumPaddingFrames) { pNumPaddingFrames = 0; return 0; }
            public int IsFormatSupported(int ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch) { ppClosestMatch = IntPtr.Zero; return 0; }

            public int GetMixFormat(out IntPtr ppDeviceFormat)
            {
                if (_failMixFormat)
                {
                    ppDeviceFormat = IntPtr.Zero;
                    return unchecked((int)0x80004005);
                }
                IntPtr p = Marshal.AllocCoTaskMem(18);
                ushort blockAlign = 4;
                Marshal.WriteInt16(p, 0, 1); // WAVE_FORMAT_PCM
                Marshal.WriteInt16(p, 2, 2);
                Marshal.WriteInt32(p, 4, 44100);
                Marshal.WriteInt32(p, 8, 44100 * blockAlign);
                Marshal.WriteInt16(p, 12, (short)blockAlign);
                Marshal.WriteInt16(p, 14, 16);
                Marshal.WriteInt16(p, 16, 0);
                ppDeviceFormat = p;
                return 0;
            }

            public int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod)
            {
                phnsDefaultDevicePeriod = 100000;
                phnsMinimumDevicePeriod = 30000;
                return 0;
            }

            public int Start() { return 0; }
            public int Stop() { return 0; }
            public int Reset() { return 0; }
            public int SetEventHandle(IntPtr eventHandle) { return 0; }

            public int GetService(ref Guid riid, out object ppv)
            {
                if (riid == CoreAudioInterop.IID_IAudioRenderClient)
                {
                    ppv = new MockRenderClient();
                    return 0;
                }
                ppv = null;
                return unchecked((int)0x80004002);
            }
        }

        private sealed class MockRenderClient : CoreAudioInterop.IAudioRenderClient
        {
            public int GetBuffer(uint NumFramesRequested, out IntPtr ppData) { ppData = IntPtr.Zero; return 0; }
            public int ReleaseBuffer(uint NumFramesWritten, uint dwFlags) { return 0; }
        }

        private static bool HasActiveDefaultRenderDevice()
        {
            CoreAudioInterop.IMMDeviceEnumerator enumerator = null;
            CoreAudioInterop.IMMDeviceCollection collection = null;
            try
            {
                enumerator = (CoreAudioInterop.IMMDeviceEnumerator)(new CoreAudioInterop.MMDeviceEnumerator());
                if (enumerator.EnumAudioEndpoints(0, CoreAudioInterop.DEVICE_STATE_ACTIVE, out collection) != 0 || collection == null)
                    return false;

                uint count;
                if (collection.GetCount(out count) != 0 || count == 0)
                    return false;

                string defaultId = CoreAudioInterop.GetWindowsDefaultPlaybackId(enumerator, 1);
                return !string.IsNullOrEmpty(defaultId);
            }
            catch
            {
                return false;
            }
            finally
            {
                CoreAudioInterop.SafeReleaseComObject(collection);
                CoreAudioInterop.SafeReleaseComObject(enumerator);
            }
        }

        private static void TestLiveEngineLoopbackAndCalibration()
        {
            if (!HasActiveDefaultRenderDevice())
            {
                Console.WriteLine("[SKIP] TestLiveEngineLoopbackAndCalibration (no active audio output device on CI runner)");
                return;
            }

            string tmpPath = Path.Combine(Path.GetTempPath(), "MultiSpeakerLiveTest_" + Guid.NewGuid().ToString("N") + ".json");
            var store = new SettingsStore(tmpPath);
            using (var eng = new AudioMirrorEngine(store))
            {
                eng.Start();
                int waited = 0;
                DiagnosticSnapshot snap = eng.GetSnapshot();
                while (snap.Devices.Count == 0 && waited < 2500)
                {
                    Thread.Sleep(50);
                    waited += 50;
                    snap = eng.GetSnapshot();
                }

                bool hasDevices = snap.Devices.Count > 0 && !string.IsNullOrEmpty(snap.AnchorId);

                // Play quiet 440Hz tone on default endpoint so loopback verifies live reception
                var en = (CoreAudioInterop.IMMDeviceEnumerator)(new CoreAudioInterop.MMDeviceEnumerator());
                CoreAudioInterop.IMMDevice defDev;
                en.GetDefaultAudioEndpoint(0, 1, out defDev);
                object oAc;
                Guid iidAc = CoreAudioInterop.IID_IAudioClient;
                defDev.Activate(ref iidAc, CoreAudioInterop.CLSCTX_ALL, IntPtr.Zero, out oAc);
                var ac = (CoreAudioInterop.IAudioClient)oAc;
                IntPtr pFmt;
                ac.GetMixFormat(out pFmt);
                AudioFormatInfo af = CoreAudioInterop.ParseWaveFormat(pFmt);
                ac.Initialize(0, 0, 2500000, 0, pFmt, IntPtr.Zero);
                object oRc;
                Guid iidRc = CoreAudioInterop.IID_IAudioRenderClient;
                ac.GetService(ref iidRc, out oRc);
                var rc = (CoreAudioInterop.IAudioRenderClient)oRc;
                uint frames = (uint)(af.SampleRate / 5);
                float[] samples = new float[frames * af.Channels];
                for (int f = 0; f < frames; f++)
                {
                    float v = (float)(Math.Sin(2.0 * Math.PI * 440.0 * f / af.SampleRate) * 0.005);
                    for (int c = 0; c < af.Channels; c++) samples[f * af.Channels + c] = v;
                }
                IntPtr pData;
                if (rc.GetBuffer(frames, out pData) == 0)
                {
                    CoreAudioInterop.EncodeFloatToBuffer(samples, (int)frames, af.Channels, af, pData);
                    rc.ReleaseBuffer(frames, 0);
                    ac.Start();
                }

                bool sawReceiving = false;
                for (int k = 0; k < 40; k++)
                {
                    if (eng.GetSnapshot().IsReceivingAudio) { sawReceiving = true; break; }
                    Thread.Sleep(25);
                }

                ac.Stop();
                Marshal.FreeCoTaskMem(pFmt);
                Marshal.ReleaseComObject(rc);
                Marshal.ReleaseComObject(ac);
                Marshal.ReleaseComObject(defDev);
                Marshal.ReleaseComObject(en);

                // 1 Hz metronome uses live mirror parity when Anchor is enabled/audible (does NOT suppress mirror).
                eng.Calibration.StartMetronome1Hz();
                Thread.Sleep(180);
                bool calStarted = eng.Calibration.IsRunning;
                bool parityNotSuppressed = !eng.IsMirrorSuppressedForCalibration;
                eng.Calibration.Stop();
                bool calStopped = !eng.Calibration.IsRunning;

                // Single-device test MUST suppress mirror while running and clear suppression when stopped.
                eng.Calibration.PlaySingleDevice(snap.AnchorId);
                Thread.Sleep(120);
                bool singleSuppressed = eng.Calibration.IsRunning && eng.IsMirrorSuppressedForCalibration;
                eng.Calibration.Stop();
                bool singleCleared = !eng.IsMirrorSuppressedForCalibration;

                // Individual card Mute / Unmute (verifies IAudioEndpointVolume COM vtable slots!)
                AudioDeviceInfo anchorBefore = null;
                for (int di = 0; di < snap.Devices.Count; di++)
                {
                    if (string.Equals(snap.Devices[di].Id, snap.AnchorId, StringComparison.OrdinalIgnoreCase))
                    {
                        anchorBefore = snap.Devices[di];
                        break;
                    }
                }
                if (anchorBefore == null) anchorBefore = snap.Devices[0];
                string targetMuteId = anchorBefore.Id;
                bool origMute = anchorBefore.IsMuted;

                eng.SetDeviceMute(targetMuteId, !origMute);
                bool singleMuted = WaitForDeviceMute(eng, targetMuteId, !origMute, 1200);
                eng.SetDeviceMute(targetMuteId, origMute);
                bool singleRestored = WaitForDeviceMute(eng, targetMuteId, origMute, 1200);

                // All-disabled safety: disabling all mutes active endpoint and enabling restores unmute.
                eng.SetAllDevicesEnabled(false);
                bool mutedAll = WaitForDeviceMute(eng, targetMuteId, true, 2000);
                eng.SetAllDevicesEnabled(true);
                bool unmutedAll = WaitForDeviceMute(eng, targetMuteId, origMute, 2000);

                eng.Stop();
                Check(hasDevices && sawReceiving && calStarted && parityNotSuppressed && calStopped &&
                      singleSuppressed && singleCleared && singleMuted && singleRestored && mutedAll && unmutedAll,
                    "Live AudioMirrorEngine + Parity Calibration + Single-Test Suppression + Mute + All-Off",
                    string.Format("devs={0}, recv={1}, parity={2}, singleSup={3}->{4}, mute={5}->{6}, allOffMute={7}->{8}",
                        snap.Devices.Count, sawReceiving, parityNotSuppressed, singleSuppressed, singleCleared, singleMuted, singleRestored, mutedAll, unmutedAll));
            }
            try { File.Delete(tmpPath); } catch { }
        }

        private static bool WaitForDeviceMute(AudioMirrorEngine eng, string deviceId, bool expectedMuted, int timeoutMs)
        {
            int waited = 0;
            while (waited <= timeoutMs)
            {
                DiagnosticSnapshot s = eng.GetSnapshot();
                for (int i = 0; i < s.Devices.Count; i++)
                {
                    if (string.Equals(s.Devices[i].Id, deviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        if (s.Devices[i].IsMuted == expectedMuted)
                            return true;
                        break;
                    }
                }
                Thread.Sleep(40);
                waited += 40;
            }
            return false;
        }

        private static void TestUiGeometryContrastAndScreenshots()
        {
            string tmpPath = Path.Combine(Path.GetTempPath(), "MultiSpeakerUiTest_" + Guid.NewGuid().ToString("N") + ".json");
            var store = new SettingsStore(tmpPath);
            string shotDir = Path.Combine(Path.GetTempPath(), "MultiSpeakerShots");
            Directory.CreateDirectory(shotDir);

            bool mainClean = true;
            int mainCount = 0;
            bool defaultEnglishOk = false;

            using (var eng = new AudioMirrorEngine(store))
            using (var form = new MainForm(eng, false))
            {
                eng.Start();
                form.Show();
                for (int w = 0; w < 20; w++)
                {
                    Application.DoEvents();
                    if (eng.GetSnapshot().Devices.Count > 0) break;
                    Thread.Sleep(40);
                }
                Application.DoEvents();

                defaultEnglishOk = form.RightToLeft == RightToLeft.No && !form.RightToLeftLayout && eng.GetSnapshot().Language == "en";

                TabControl tc = FindTabControl(form);
                // Verify Default English UI at both DefaultSize and MinimumSize across all 3 tabs
                Size[] testSizes = new Size[] { form.Size, form.MinimumSize };
                for (int si = 0; si < testSizes.Length; si++)
                {
                    form.Size = testSizes[si];
                    Application.DoEvents();
                    if (tc != null)
                    {
                        for (int t = 0; t < tc.TabPages.Count; t++)
                        {
                            tc.SelectedIndex = t;
                            Application.DoEvents();
                            CheckContainerTree(form, ref mainClean, ref mainCount, "MainEn(" + testSizes[si].Width + "x" + testSizes[si].Height + ")_Tab" + t);
                            if (si == 0)
                            {
                                using (var bmp = new Bitmap(form.Width, form.Height))
                                {
                                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                                    bmp.Save(Path.Combine(shotDir, "main_en_tab_" + t + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                                }
                            }
                        }
                    }
                }

                // Live-switch across ALL 9 languages on DefaultSize and check every tab & RTL/LTR layout
                form.Size = new Size(920, 770);
                IList<LanguageOption> langs = AppLocalization.SupportedLanguages;
                for (int li = 0; li < langs.Count; li++)
                {
                    string code = langs[li].Code;
                    eng.SetLanguage(code);
                    for (int w = 0; w < 10; w++)
                    {
                        Application.DoEvents();
                        if (eng.GetSnapshot().Language == code &&
                            ((langs[li].IsRtl && form.RightToLeft == RightToLeft.Yes) || (!langs[li].IsRtl && form.RightToLeft == RightToLeft.No)))
                            break;
                        Thread.Sleep(25);
                    }
                    Application.DoEvents();
                    if (tc != null)
                    {
                        for (int t = 0; t < tc.TabPages.Count; t++)
                        {
                            tc.SelectedIndex = t;
                            Application.DoEvents();
                            CheckContainerTree(form, ref mainClean, ref mainCount, "Main_" + code + "_Tab" + t);
                            if (code == "fa" && (t == 0 || t == 2))
                            {
                                using (var bmp = new Bitmap(form.Width, form.Height))
                                {
                                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                                    bmp.Save(Path.Combine(shotDir, "main_fa_tab_" + t + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                                }
                            }
                        }
                    }
                }

                // Reset back to English default before SpeakerCard test
                eng.SetLanguage("en");
                AppLocalization.CurrentLanguage = "en";
                Application.DoEvents();

                // Host SpeakerCardControl inside a real Form (English default & RTL Persian check)
                using (var cardHost = new Form { Size = new Size(800, 420), RightToLeft = RightToLeft.No, RightToLeftLayout = false, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) })
                {
                    var cardBt = new SpeakerCardControl("SIM_BT") { Dock = DockStyle.Top };
                    var cardWired = new SpeakerCardControl("SIM_WIRED") { Dock = DockStyle.Top };
                    cardHost.Controls.Add(cardWired);
                    cardHost.Controls.Add(cardBt);
                    cardBt.Bind(new AudioDeviceInfo
                    {
                        Id = "SIM_BT", Name = "Headphones (AirPods Pro)", Kind = DeviceKind.Bluetooth,
                        IsBluetooth = true, Enabled = true, IsAnchor = true, IsCaptureSource = true, VolumePercent = 82,
                        DelayMs = 0, RuntimeStatus = AppLocalization.T("en", "rt_anchor_live")
                    }, "en");
                    cardWired.Bind(new AudioDeviceInfo
                    {
                        Id = "SIM_WIRED", Name = "Speakers (Realtek(R) Audio)", Kind = DeviceKind.InternalSpeaker,
                        IsBluetooth = false, Enabled = true, IsAnchor = false, IsCaptureSource = false, VolumePercent = 70,
                        DelayMs = 170, CurrentPaddingMs = 15, TargetPaddingMs = 15,
                        FormatDescription = "48000Hz/2ch/32b(Float32)", RuntimeStatus = AppLocalization.T("en", "rt_conn_live")
                    }, "en");
                    cardHost.Show();
                    Application.DoEvents();

                    CheckContainerTree(cardBt, ref mainClean, ref mainCount, "CardBT_en");
                    CheckContainerTree(cardWired, ref mainClean, ref mainCount, "CardWired_en");

                    using (var cbmp = new Bitmap(cardHost.Width, cardHost.Height))
                    {
                        cardHost.DrawToBitmap(cbmp, new Rectangle(0, 0, cardHost.Width, cardHost.Height));
                        cbmp.Save(Path.Combine(shotDir, "speaker_card_en.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }

                Control[] foundFooter = form.Controls.Find("lnkAuthorFooter", true);
                var authorLink = foundFooter != null && foundFooter.Length > 0 ? foundFooter[0] as LinkLabel : null;
                bool authorUiOk = authorLink != null
                    && authorLink.TabStop
                    && authorLink.Text.Contains("Moein Eshaghian")
                    && authorLink.LinkArea.Length > 0
                    && MainForm.IsAllowedExternalUrl(MainForm.AuthorGithubUrl)
                    && MainForm.IsAllowedExternalUrl("https://www.linkedin.com/in/moein")
                    && !MainForm.IsAllowedExternalUrl("http://github.com/moein1213")
                    && !MainForm.IsAllowedExternalUrl("file:///C:/Windows/win.ini")
                    && !MainForm.IsAllowedExternalUrl("https://evil-github.com/moein1213")
                    && !MainForm.IsAllowedExternalUrl("javascript:alert(1)")
                    && !MainForm.IsAllowedExternalUrl("");

                Check(authorUiOk,
                    "MainForm Author Ownership Link & Safe HTTPS URL Allowlist",
                    string.Format("url={0}, text={1}", MainForm.AuthorGithubUrl, authorLink != null ? authorLink.Text : "missing"));

                form.RequestGracefulExit();
                eng.Stop();
                Application.DoEvents();
            }

            // Verify SetupWizardForm & UninstallForm across all 9 languages!
            bool installerClean = true;
            int installerCount = 0;
            bool setupDefaultEn = false;
            var opts = new InstallOptions
            {
                TargetDir = @"C:\Users\TestUser\AppData\Local\Programs\MultiSpeakerSync",
                CreateDesktopShortcut = true,
                CreateStartMenuShortcut = true,
                EnableAutoStart = true,
                LaunchAfterInstall = false,
                Language = AppLocalization.DefaultLanguage
            };
            using (var setupForm = new SetupWizardForm(opts))
            {
                setupForm.StartPosition = FormStartPosition.Manual;
                setupForm.Location = new Point(-3000, -3000);
                setupForm.Show();
                Application.DoEvents();
                setupDefaultEn = setupForm.RightToLeft == RightToLeft.No && !setupForm.RightToLeftLayout;

                IList<LanguageOption> langs = AppLocalization.SupportedLanguages;
                for (int li = 0; li < langs.Count; li++)
                {
                    string code = langs[li].Code;
                    setupForm.SetLanguage(code);
                    Application.DoEvents();
                    CheckContainerTree(setupForm, ref installerClean, ref installerCount, "SetupWizardForm_" + code);
                    if (code == "en" || code == "fa")
                    {
                        using (var sbmp = new Bitmap(setupForm.Width, setupForm.Height))
                        {
                            setupForm.DrawToBitmap(sbmp, new Rectangle(0, 0, setupForm.Width, setupForm.Height));
                            sbmp.Save(Path.Combine(shotDir, "setup_wizard_" + code + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
            }

            string[] uninstLangs = new string[] { "en", "fa", "de" };
            for (int u = 0; u < uninstLangs.Length; u++)
            {
                using (var uninstForm = new UninstallForm(opts.TargetDir, uninstLangs[u]))
                {
                    uninstForm.StartPosition = FormStartPosition.Manual;
                    uninstForm.Location = new Point(-3000, -3000);
                    uninstForm.Show();
                    Application.DoEvents();
                    CheckContainerTree(uninstForm, ref installerClean, ref installerCount, "UninstallForm_" + uninstLangs[u]);
                    if (uninstLangs[u] == "en")
                    {
                        using (var ubmp = new Bitmap(uninstForm.Width, uninstForm.Height))
                        {
                            uninstForm.DrawToBitmap(ubmp, new Rectangle(0, 0, uninstForm.Width, uninstForm.Height));
                            ubmp.Save(Path.Combine(shotDir, "uninstall_en.png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
            }

            AppLocalization.CurrentLanguage = "en";
            double borderRatio = ThemeTokens.ComputeContrastRatio(ThemeTokens.BorderSubtle, ThemeTokens.SurfaceBg);
            Check(mainClean && defaultEnglishOk && mainCount >= 800 && borderRatio >= 3.0,
                "MainForm (Default EN + All 9 Languages) + SpeakerCard Geometry, TextFit & Contrast",
                string.Format("defaultEn={0}, checks={1}, borderContrast={2:F2}, shots={3}", defaultEnglishOk, mainCount, borderRatio, shotDir));
            Check(installerClean && setupDefaultEn && installerCount >= 100,
                "SetupWizardForm (All 9 Languages) + UninstallForm Geometry, TextFit & Contrast",
                string.Format("defaultEn={0}, checks={1}", setupDefaultEn, installerCount));

            try { File.Delete(tmpPath); } catch { }
        }

        private static void CheckContainerTree(Control root, ref bool ok, ref int count, string scope)
        {
            var children = new List<Control>();
            foreach (Control c in root.Controls)
            {
                if (!c.Visible) continue;
                children.Add(c);
                count++;

                if (c.Left < -1 || c.Top < -1 || c.Right > root.ClientSize.Width + 2 || c.Bottom > root.ClientSize.Height + 2)
                {
                    if (!(root is FlowLayoutPanel))
                    {
                        Console.WriteLine("  [UI CLIP] " + scope + ": " + c.GetType().Name + " '" + c.Text + "' bounds=" + c.Bounds + " in " + root.GetType().Name + " client=" + root.ClientSize);
                        ok = false;
                    }
                }

                if ((c is Label || c is Button || c is CheckBox || c is TextBox) && !string.IsNullOrEmpty(c.Text))
                {
                    Color effBg = ResolveEffectiveBackColor(c);
                    double cr = ThemeTokens.ComputeContrastRatio(c.ForeColor, effBg);
                    if (cr < 4.5)
                    {
                        Console.WriteLine("  [UI CONTRAST] " + scope + ": " + cr.ToString("F2") + " on " + c.GetType().Name + " '" + c.Text + "'");
                        ok = false;
                    }
                    var linkLbl = c as LinkLabel;
                    if (linkLbl != null)
                    {
                        double lcr = ThemeTokens.ComputeContrastRatio(linkLbl.LinkColor, effBg);
                        if (lcr < 4.5)
                        {
                            Console.WriteLine("  [LINK CONTRAST] " + scope + ": " + lcr.ToString("F2") + " on LinkLabel '" + linkLbl.Text + "'");
                            ok = false;
                        }
                    }
                }

                // Verify single-line Button labels fit horizontally without truncation or clipping
                if (c is Button && !string.IsNullOrEmpty(c.Text))
                {
                    Size measured = TextRenderer.MeasureText(c.Text, c.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine);
                    if (measured.Width > c.ClientSize.Width - 4 || measured.Height > c.ClientSize.Height - 2)
                    {
                        Console.WriteLine("  [BTN TEXT FIT] " + scope + ": '" + c.Text + "' text=" + measured + " client=" + c.ClientSize);
                        ok = false;
                    }
                }

                // Verify multiline TextBox content fits vertically inside clientHeight without slicing bottom line
                var tb = c as TextBox;
                if (tb != null && tb.Multiline && !string.IsNullOrEmpty(tb.Text))
                {
                    Size measured = TextRenderer.MeasureText(tb.Text, tb.Font, new Size(Math.Max(20, tb.ClientSize.Width - 20), int.MaxValue), TextFormatFlags.WordBreak);
                    if (measured.Height > tb.ClientSize.Height)
                    {
                        Console.WriteLine("  [TEXTBOX OVERFLOW] " + scope + ": textHeight=" + measured.Height + " > clientHeight=" + tb.ClientSize.Height);
                        ok = false;
                    }
                }

                if (c.Controls.Count > 0)
                    CheckContainerTree(c, ref ok, ref count, scope);
            }

            if (!(root is TabControl) && !(root is MenuStrip))
            {
                for (int i = 0; i < children.Count; i++)
                {
                    for (int j = i + 1; j < children.Count; j++)
                    {
                        if (children[i].Bounds.IntersectsWith(children[j].Bounds))
                        {
                            Console.WriteLine("  [UI OVERLAP] " + scope + ": " + children[i].GetType().Name + " " + children[i].Bounds + " vs " + children[j].GetType().Name + " " + children[j].Bounds);
                            ok = false;
                        }
                    }
                }
            }
        }

        private static Color ResolveEffectiveBackColor(Control c)
        {
            Control cur = c;
            while (cur != null)
            {
                if (cur.BackColor.A == 255 && cur.BackColor != Color.Transparent)
                    return cur.BackColor;
                cur = cur.Parent;
            }
            return ThemeTokens.SurfaceBg;
        }

        private static TabControl FindTabControl(Control root)
        {
            foreach (Control c in root.Controls)
            {
                var tc = c as TabControl;
                if (tc != null) return tc;
                tc = FindTabControl(c);
                if (tc != null) return tc;
            }
            return null;
        }
    }
}
