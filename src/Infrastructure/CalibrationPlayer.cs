using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using MultiSpeakerSync.Domain;

namespace MultiSpeakerSync.Infrastructure
{
    public enum CalibrationMode
    {
        None = 0,
        GentleChimeAll = 1,
        Metronome1HzAll = 2,
        SingleDeviceChime = 3
    }

    // Streams test chimes and 1 Hz calibration clicks in 20 ms chunks inside a 100 ms WASAPI buffer.
    // When live mirroring is active, all-speaker tests render exclusively into CaptureSource so the
    // clicks traverse the exact same Loopback -> DelayRing -> Resampler path as real media apps.
    public sealed class CalibrationPlayer : IDisposable
    {
        private readonly object _syncLock = new object();
        private readonly Func<DiagnosticSnapshot> _snapshotProvider;
        private readonly Action<bool> _suppressMirrorCallback;

        private Thread _thread;
        private ManualResetEvent _stopEvent;
        private volatile CalibrationMode _activeMode;

        public CalibrationMode ActiveMode { get { return _activeMode; } }
        public bool IsRunning { get { return _activeMode != CalibrationMode.None; } }

        public static int ResolveDurationMs(CalibrationMode mode)
        {
            if (mode == CalibrationMode.Metronome1HzAll) return 45000;
            if (mode == CalibrationMode.GentleChimeAll) return 2100;
            return 1550;
        }

        public event Action StateChanged;

        public CalibrationPlayer(Func<DiagnosticSnapshot> snapshotProvider, Action<bool> suppressMirrorCallback)
        {
            _snapshotProvider = snapshotProvider;
            _suppressMirrorCallback = suppressMirrorCallback;
        }

        public void StartChimeAll()
        {
            StartInternal(CalibrationMode.GentleChimeAll, null);
        }

        public void StartMetronome1Hz()
        {
            if (_activeMode == CalibrationMode.Metronome1HzAll)
            {
                Stop();
                return;
            }
            StartInternal(CalibrationMode.Metronome1HzAll, null);
        }

        public void PlaySingleDevice(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            StartInternal(CalibrationMode.SingleDeviceChime, deviceId);
        }

        public void Stop()
        {
            Thread toJoin = null;
            lock (_syncLock)
            {
                if (_stopEvent != null)
                {
                    try { _stopEvent.Set(); } catch { }
                }
                toJoin = _thread;
            }
            if (toJoin != null && toJoin.IsAlive && Thread.CurrentThread != toJoin)
            {
                try { toJoin.Join(1400); } catch { }
            }
            lock (_syncLock)
            {
                _activeMode = CalibrationMode.None;
                _thread = null;
                if (_stopEvent != null) { try { _stopEvent.Dispose(); } catch { } _stopEvent = null; }
            }
            SetMirrorSuppressed(false);
            NotifyChanged();
        }

        private void StartInternal(CalibrationMode mode, string singleDeviceId)
        {
            Stop();
            lock (_syncLock)
            {
                _stopEvent = new ManualResetEvent(false);
                _activeMode = mode;
                var stopRef = _stopEvent;
                _thread = new Thread(() => RunStream(mode, singleDeviceId, stopRef))
                {
                    IsBackground = true,
                    Priority = ThreadPriority.AboveNormal,
                    Name = "CalibrationPlayer"
                };
                _thread.SetApartmentState(ApartmentState.MTA);
                _thread.Start();
            }
            NotifyChanged();
        }

        private void SetMirrorSuppressed(bool suppress)
        {
            Action<bool> cb = _suppressMirrorCallback;
            if (cb != null)
            {
                try { cb(suppress); } catch { }
            }
        }

        private sealed class CalTarget : IDisposable
        {
            public string DeviceId;
            public string Name;
            public bool IsBluetooth;
            public CoreAudioInterop.IMMDevice Device;
            public CoreAudioInterop.IAudioClient AudioClient;
            public CoreAudioInterop.IAudioRenderClient RenderClient;
            public AudioFormatInfo Format;
            public uint BufferFrames;
            public int TargetPaddingFrames;
            public DelayRingBuffer DelayRing;
            public ContinuousResampler Resampler;
            public BufferSyncController Sync;
            public AudioOutputQueue OutputQueue;
            public float[] ChannelScratch;
            public float[] DelayScratch;
            public float[] ResampleScratch;
            public float[] EncodeScratch;
            public bool Started;

            public void Dispose()
            {
                if (AudioClient != null)
                {
                    if (Started) { try { AudioClient.Stop(); } catch { } }
                    CoreAudioInterop.SafeReleaseComObject(AudioClient);
                    AudioClient = null;
                }
                if (RenderClient != null) { CoreAudioInterop.SafeReleaseComObject(RenderClient); RenderClient = null; }
                if (Device != null) { CoreAudioInterop.SafeReleaseComObject(Device); Device = null; }
            }
        }

        private void RunStream(CalibrationMode mode, string singleDeviceId, ManualResetEvent stopEvt)
        {
            const int baseRate = 48000;
            const int chunkMs = 20;
            const int chunkFrames = (baseRate * chunkMs) / 1000;

            var targets = new List<CalTarget>();
            CoreAudioInterop.IMMDeviceEnumerator enumerator = null;
            bool suppressedMirror = false;

            try
            {
                enumerator = (CoreAudioInterop.IMMDeviceEnumerator)(new CoreAudioInterop.MMDeviceEnumerator());
                DiagnosticSnapshot snap = _snapshotProvider != null ? _snapshotProvider() : new DiagnosticSnapshot();
                List<AudioDeviceInfo> devices = snap.Devices ?? new List<AudioDeviceInfo>();

                bool useLiveMirrorParity = false;
                var selected = new List<AudioDeviceInfo>();

                if (mode == CalibrationMode.SingleDeviceChime && !string.IsNullOrEmpty(singleDeviceId))
                {
                    // Suppress mirroring so testing the Anchor never bleeds onto secondary speakers.
                    SetMirrorSuppressed(true);
                    suppressedMirror = true;
                    Thread.Sleep(30);

                    AudioDeviceInfo found = FindDevice(devices, singleDeviceId);
                    AudioDeviceInfo single = found != null ? found.Clone() : new AudioDeviceInfo { Id = singleDeviceId, Name = singleDeviceId, Enabled = true };
                    single.DelayMs = 0;
                    selected.Add(single);
                }
                else
                {
                    AudioDeviceInfo capInfo = FindDevice(devices, snap.CaptureSourceId);
                    bool canUseCaptureParity =
                        snap.MirrorEnabled &&
                        snap.State != EngineState.Error &&
                        capInfo != null &&
                        capInfo.Enabled &&
                        !capInfo.IsMuted &&
                        capInfo.VolumePercent > 0;

                    if (canUseCaptureParity)
                    {
                        AudioDeviceInfo capClone = capInfo.Clone();
                        capClone.DelayMs = 0;
                        selected.Add(capClone);
                        useLiveMirrorParity = true;
                    }
                    else
                    {
                        SetMirrorSuppressed(true);
                        suppressedMirror = true;
                        Thread.Sleep(30);

                        for (int i = 0; i < devices.Count; i++)
                        {
                            if (devices[i].Enabled) selected.Add(devices[i].Clone());
                        }
                    }
                }

                for (int i = 0; i < selected.Count; i++)
                {
                    CalTarget ct = TryOpenTarget(enumerator, selected[i], baseRate);
                    if (ct != null) targets.Add(ct);
                }

                // Fallback to direct multi-target if capture parity endpoint couldn't open.
                if (targets.Count == 0 && useLiveMirrorParity)
                {
                    useLiveMirrorParity = false;
                    SetMirrorSuppressed(true);
                    suppressedMirror = true;
                    Thread.Sleep(30);
                    for (int i = 0; i < devices.Count; i++)
                    {
                        if (devices[i].Enabled)
                        {
                            CalTarget ct = TryOpenTarget(enumerator, devices[i], baseRate);
                            if (ct != null) targets.Add(ct);
                        }
                    }
                }

                if (targets.Count == 0)
                {
                    AppLog.Write("CalibrationPlayer: no active targets available.");
                    return;
                }

                for (int i = 0; i < targets.Count; i++)
                {
                    CalTarget t = targets[i];
                    uint pre = (uint)Math.Min(t.BufferFrames / 2, t.TargetPaddingFrames);
                    if (pre > 0)
                    {
                        IntPtr pPre;
                        if (t.RenderClient.GetBuffer(pre, out pPre) == 0)
                            t.RenderClient.ReleaseBuffer(pre, CoreAudioInterop.AUDCLNT_BUFFERFLAGS_SILENT);
                    }
                    if (t.AudioClient.Start() == 0)
                        t.Started = true;
                }

                float[] baseChunk = new float[chunkFrames * 2];
                int maxDurationMs = ResolveDurationMs(mode);
                int totalTicks = maxDurationMs / chunkMs;
                long sampleFrameCursor = 0;
                const int leadFrames = (int)(baseRate * 0.16);

                var sw = Stopwatch.StartNew();
                for (int tick = 0; tick < totalTicks; tick++)
                {
                    if (stopEvt.WaitOne(0)) break;

                    List<AudioDeviceInfo> latest = null;
                    if (!useLiveMirrorParity && mode != CalibrationMode.SingleDeviceChime && _snapshotProvider != null)
                        latest = _snapshotProvider().Devices;

                    GenerateTestAudio(mode, baseChunk, chunkFrames, baseRate, sampleFrameCursor, leadFrames);
                    sampleFrameCursor += chunkFrames;

                    long nowMs = sw.ElapsedMilliseconds;
                    for (int i = 0; i < targets.Count; i++)
                    {
                        CalTarget t = targets[i];
                        if (!t.Started) continue;

                        if (latest != null)
                        {
                            AudioDeviceInfo updated = FindDevice(latest, t.DeviceId);
                            if (updated != null)
                            {
                                int delayFrames = (baseRate * updated.DelayMs) / 1000;
                                t.DelayRing.SetDelayFrames(delayFrames, (baseRate * 12) / 1000);
                            }
                        }

                        uint padding = 0;
                        if (t.AudioClient.GetCurrentPadding(out padding) != 0) continue;

                        t.Sync.AdaptToPacketMs(chunkMs);
                        double rateAdj = t.Sync.Step(padding, true, true, t.OutputQueue.BufferedFrames, nowMs);

                        ChannelMatrix.Convert(baseChunk, chunkFrames, 2, t.ChannelScratch, t.Format.Channels);
                        t.DelayRing.WriteAndReadDelayed(t.ChannelScratch, t.DelayScratch, chunkFrames);

                        double ratio = ((double)t.Format.SampleRate / baseRate) * rateAdj;
                        int outFrames = t.Resampler.Process(t.DelayScratch, chunkFrames, ratio, t.ResampleScratch);
                        t.OutputQueue.Enqueue(t.ResampleScratch, outFrames);

                        uint avail = t.BufferFrames > padding ? (t.BufferFrames - padding) : 0;
                        int toWrite = Math.Min(t.OutputQueue.BufferedFrames, (int)avail);
                        if (toWrite > 0)
                        {
                            int pulled = t.OutputQueue.Dequeue(t.EncodeScratch, toWrite);
                            if (pulled > 0)
                            {
                                IntPtr pOut;
                                if (t.RenderClient.GetBuffer((uint)pulled, out pOut) == 0)
                                {
                                    CoreAudioInterop.EncodeFloatToBuffer(t.EncodeScratch, pulled, t.Format.Channels, t.Format, pOut);
                                    t.RenderClient.ReleaseBuffer((uint)pulled, 0);
                                }
                            }
                        }
                    }

                    long targetElapsed = (long)(tick + 1) * chunkMs;
                    int waitMs = (int)(targetElapsed - sw.ElapsedMilliseconds);
                    if (waitMs > 0)
                    {
                        if (stopEvt.WaitOne(waitMs)) break;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.WriteError("CalibrationPlayer error: " + ex.Message);
            }
            finally
            {
                for (int i = 0; i < targets.Count; i++) targets[i].Dispose();
                if (enumerator != null) { try { Marshal.ReleaseComObject(enumerator); } catch { } }
                if (suppressedMirror) SetMirrorSuppressed(false);
                lock (_syncLock)
                {
                    if (_stopEvent == stopEvt)
                        _activeMode = CalibrationMode.None;
                }
                NotifyChanged();
            }
        }

        private static CalTarget TryOpenTarget(CoreAudioInterop.IMMDeviceEnumerator enumerator, AudioDeviceInfo info, int baseRate)
        {
            CoreAudioInterop.IMMDevice dev = null;
            CoreAudioInterop.IAudioClient ac = null;
            CoreAudioInterop.IAudioRenderClient rc = null;
            try
            {
                if (enumerator.GetDevice(info.Id, out dev) != 0 || dev == null) return null;

                var fallbackFmt = new AudioFormatInfo
                {
                    SampleRate = baseRate,
                    Channels = 2,
                    BitsPerSample = 32,
                    ValidBitsPerSample = 32,
                    BlockAlign = 8,
                    Kind = SampleFormatKind.Float32
                };

                AudioFormatInfo fmt;
                uint bufFrames;
                int hr;
                string failStage;
                if (!CoreAudioInterop.TryOpenAudioRenderClient(
                        dev,
                        1400000,
                        fallbackFmt,
                        true,
                        out ac,
                        out rc,
                        out fmt,
                        out bufFrames,
                        out hr,
                        out failStage))
                {
                    return null;
                }

                var sync = new BufferSyncController(info.IsBluetooth, fmt.SampleRate, (int)bufFrames);
                sync.AdaptToPacketMs(20);
                var ring = new DelayRingBuffer(baseRate, fmt.Channels);
                ring.Reset((baseRate * AppSettings.ClampDelay(info.DelayMs)) / 1000);
                int maxOutScratch = Math.Max(4096, (int)Math.Ceiling(2048.0 * fmt.SampleRate / baseRate) + 256);

                var ct = new CalTarget
                {
                    DeviceId = info.Id,
                    Name = info.Name,
                    IsBluetooth = info.IsBluetooth,
                    Device = dev,
                    AudioClient = ac,
                    RenderClient = rc,
                    Format = fmt,
                    BufferFrames = bufFrames,
                    TargetPaddingFrames = sync.TargetPaddingFrames,
                    DelayRing = ring,
                    Resampler = new ContinuousResampler(fmt.Channels),
                    Sync = sync,
                    OutputQueue = new AudioOutputQueue(Math.Max(fmt.SampleRate / 2, 24000), fmt.Channels),
                    ChannelScratch = new float[2048 * fmt.Channels],
                    DelayScratch = new float[2048 * fmt.Channels],
                    ResampleScratch = new float[maxOutScratch * fmt.Channels],
                    EncodeScratch = new float[Math.Max((int)bufFrames, maxOutScratch) * fmt.Channels]
                };
                dev = null; ac = null; rc = null;
                return ct;
            }
            catch
            {
                return null;
            }
            finally
            {
                CoreAudioInterop.SafeReleaseComObject(rc);
                CoreAudioInterop.SafeReleaseComObject(ac);
                CoreAudioInterop.SafeReleaseComObject(dev);
            }
        }

        private static void GenerateTestAudio(
            CalibrationMode mode,
            float[] dstStereo,
            int frames,
            int sampleRate,
            long startFrame,
            int leadFrames)
        {
            Array.Clear(dstStereo, 0, frames * 2);

            if (mode == CalibrationMode.Metronome1HzAll)
            {
                int clickSamples = (sampleRate * 14) / 1000;
                for (int f = 0; f < frames; f++)
                {
                    long g = startFrame + f;
                    if (g < leadFrames) continue;
                    long posInSec = (g - leadFrames) % sampleRate;
                    if (posInSec < clickSamples)
                    {
                        double env = Math.Sin(Math.PI * ((double)posInSec / clickSamples));
                        double t = (double)posInSec / sampleRate;
                        float v = (float)(Math.Sin(2.0 * Math.PI * 1174.66 * t) * env * 0.28);
                        dstStereo[f * 2] = v;
                        dstStereo[f * 2 + 1] = v;
                    }
                }
                return;
            }

            int noteTotal = (int)(sampleRate * 1.15);
            for (int f = 0; f < frames; f++)
            {
                long g = startFrame + f;
                if (g < leadFrames || g >= leadFrames + noteTotal) continue;
                long idx = g - leadFrames;
                double progress = (double)idx / noteTotal;
                double freq = progress < 0.333 ? 523.25 : (progress < 0.666 ? 659.25 : 783.99);
                double notePhase = (progress % 0.333) / 0.333;
                double env = Math.Sin(Math.PI * notePhase) * 0.22;
                double t = (double)idx / sampleRate;
                float v = (float)(Math.Sin(2.0 * Math.PI * freq * t) * env);
                dstStereo[f * 2] = v;
                dstStereo[f * 2 + 1] = v;
            }
        }

        private static AudioDeviceInfo FindDevice(List<AudioDeviceInfo> list, string id)
        {
            if (list == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return list[i];
            }
            return null;
        }

        private void NotifyChanged()
        {
            Action cb = StateChanged;
            if (cb != null) cb();
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
