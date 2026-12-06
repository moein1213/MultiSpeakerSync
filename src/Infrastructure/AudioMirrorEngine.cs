using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using MultiSpeakerSync.Domain;

namespace MultiSpeakerSync.Infrastructure
{
    public sealed class AudioMirrorEngine : IDisposable
    {
        private struct VolMuteState
        {
            public bool IsMuted;
            public int VolumePercent;
        }

        private sealed class RenderTarget : IDisposable
        {
            public string Id;
            public string Name;
            public bool IsBluetooth;
            public CoreAudioInterop.IMMDevice Device;
            public CoreAudioInterop.IAudioClient AudioClient;
            public CoreAudioInterop.IAudioRenderClient RenderClient;
            public uint BufferFrames;
            public AudioFormatInfo TargetFormat;
            public DelayRingBuffer DelayRing;
            public ContinuousResampler Resampler;
            public BufferSyncController SyncController;
            public AudioOutputQueue OutputQueue;
            public float[] ChannelScratch;
            public float[] DelayScratch;
            public float[] ResampleScratch;
            public float[] EncodeScratch;
            public bool IsStarted;
            public int AppliedDelayMs;
            public TargetCircuitState CircuitState;
            public int FailCount;
            public long NextRetryTickMs;
            public ErrorInfo LastError;
            public bool HadSuccessBefore;

            public void EnsureScratchCapacity(int srcFrames, int srcRate)
            {
                int ch = Math.Max(1, TargetFormat.Channels);
                int needIn = (srcFrames + 64) * ch;
                if (ChannelScratch == null || ChannelScratch.Length < needIn)
                    ChannelScratch = new float[needIn];
                if (DelayScratch == null || DelayScratch.Length < needIn)
                    DelayScratch = new float[needIn];

                double ratioCeil = Math.Max(5.0, ((double)TargetFormat.SampleRate / Math.Max(8000, srcRate)) + 1.0);
                int needOut = (int)Math.Ceiling(srcFrames * ratioCeil + 128) * ch;
                if (ResampleScratch == null || ResampleScratch.Length < needOut)
                    ResampleScratch = new float[needOut];

                int needEnc = Math.Max((int)BufferFrames + 64, needOut / ch + 64) * ch;
                if (EncodeScratch == null || EncodeScratch.Length < needEnc)
                    EncodeScratch = new float[needEnc];
            }

            public void StopAndReset(int currentDelayMs, int srcRate)
            {
                if (IsStarted && AudioClient != null)
                {
                    try { AudioClient.Stop(); } catch { }
                    try { AudioClient.Reset(); } catch { }
                    IsStarted = false;
                }
                if (DelayRing != null)
                    DelayRing.Reset((srcRate * currentDelayMs) / 1000);
                if (Resampler != null)
                    Resampler.Reset();
                if (SyncController != null)
                    SyncController.ResetStream();
                if (OutputQueue != null)
                    OutputQueue.Clear();
            }

            public void DisposeRenderResourcesOnly()
            {
                if (IsStarted && AudioClient != null)
                {
                    try { AudioClient.Stop(); } catch { }
                    try { AudioClient.Reset(); } catch { }
                    IsStarted = false;
                }
                if (OutputQueue != null) OutputQueue.Clear();
                if (RenderClient != null) { try { Marshal.ReleaseComObject(RenderClient); } catch { } RenderClient = null; }
                if (AudioClient != null) { try { Marshal.ReleaseComObject(AudioClient); } catch { } AudioClient = null; }
                if (Device != null) { try { Marshal.ReleaseComObject(Device); } catch { } Device = null; }
            }

            public void Dispose()
            {
                DisposeRenderResourcesOnly();
            }
        }

        private readonly SettingsStore _settingsStore;
        private readonly object _stateLock = new object();
        private readonly uint _selfPid = (uint)Process.GetCurrentProcess().Id;
        private readonly Guid _appVolumeContext = Guid.NewGuid();
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private AppSettings _settings;
        private DiagnosticSnapshot _snapshot = new DiagnosticSnapshot();
        private readonly Dictionary<string, VolMuteState> _volCache = new Dictionary<string, VolMuteState>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, EndpointVolumeWatcher> _volWatchers = new Dictionary<string, EndpointVolumeWatcher>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _autoMutedIds = new List<string>();

        private Thread _worker;
        private volatile bool _running;
        private volatile bool _reconcileRequested = true;
        private volatile bool _resetCircuitsRequested = false;
        private volatile bool _suppressMirrorForCalibration = false;
        private volatile string _captureOverrideId = null;

        private readonly AutoResetEvent _wakeEvent = new AutoResetEvent(false);
        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);

        private string _originalDefaultConsoleId = "";
        private string _originalDefaultMultimediaId = "";
        private string _lastAppliedAnchorId = "";
        private bool _capturedOriginalDefaults = false;

        public CalibrationPlayer Calibration { get; private set; }
        public bool IsMirrorSuppressedForCalibration { get { return _suppressMirrorForCalibration; } }

        public event Action StateChanged;

        public AudioMirrorEngine(SettingsStore settingsStore)
        {
            _settingsStore = settingsStore ?? new SettingsStore();
            _settings = _settingsStore.Load();
            AppLocalization.CurrentLanguage = _settings.Language;
            Calibration = new CalibrationPlayer(GetSnapshot, SetCalibrationMirrorSuppressed);
        }

        private void SetCalibrationMirrorSuppressed(bool suppress)
        {
            _suppressMirrorForCalibration = suppress;
            _wakeEvent.Set();
        }

        public DiagnosticSnapshot GetSnapshot()
        {
            lock (_stateLock)
            {
                var copy = new DiagnosticSnapshot
                {
                    State = _snapshot.State,
                    AnchorId = _snapshot.AnchorId,
                    AnchorName = _snapshot.AnchorName,
                    CaptureSourceId = _snapshot.CaptureSourceId,
                    CaptureSourceName = _snapshot.CaptureSourceName,
                    IsReceivingAudio = _snapshot.IsReceivingAudio,
                    PeakLevel = _snapshot.PeakLevel,
                    MirrorEnabled = _settings.MirrorEnabled,
                    MasterVolumeLink = _settings.MasterVolumeLink,
                    AutoFollowAudio = _settings.AutoFollowAudio,
                    RestoreDefaultOnExit = _settings.RestoreDefaultOnExit,
                    ActiveRenderCount = _snapshot.ActiveRenderCount,
                    EnabledSpeakerCount = _snapshot.EnabledSpeakerCount,
                    NonAnchorStreamDeviceId = _snapshot.NonAnchorStreamDeviceId,
                    NonAnchorStreamDeviceName = _snapshot.NonAnchorStreamDeviceName,
                    AnchorWarningMessage = _snapshot.AnchorWarningMessage,
                    WarningMessage = _snapshot.WarningMessage,
                    Language = _settings.Language,
                    LastErrorInfo = _snapshot.LastErrorInfo
                };
                for (int i = 0; i < _snapshot.Devices.Count; i++)
                    copy.Devices.Add(_snapshot.Devices[i].Clone());
                return copy;
            }
        }

        public List<AudioDeviceInfo> GetDevicesSnapshot()
        {
            lock (_stateLock)
            {
                var list = new List<AudioDeviceInfo>(_snapshot.Devices.Count);
                for (int i = 0; i < _snapshot.Devices.Count; i++)
                    list.Add(_snapshot.Devices[i].Clone());
                return list;
            }
        }

        public void Start()
        {
            if (_running) return;
            AppLog.Write("AudioMirrorEngine starting (PID=" + _selfPid + ")");
            _running = true;
            _stopEvent.Reset();
            _reconcileRequested = true;
            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
                Name = "AudioMirrorWorker"
            };
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Start();
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            try { Calibration.Stop(); } catch { }
            try { _stopEvent.Set(); } catch { }
            try { _wakeEvent.Set(); } catch { }
            if (_worker != null && _worker.IsAlive && Thread.CurrentThread != _worker)
                _worker.Join(2500);

            RestoreOriginalDefaultsIfNeeded();
            AppLog.Write("AudioMirrorEngine stopped cleanly.");
        }

        public void SetMirrorEnabled(bool enabled)
        {
            lock (_stateLock)
            {
                _settings.MirrorEnabled = enabled;
                _settingsStore.Save(_settings);
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
        }

        public void SetMasterVolumeLink(bool linked)
        {
            lock (_stateLock)
            {
                _settings.MasterVolumeLink = linked;
                _settingsStore.Save(_settings);
            }
            _wakeEvent.Set();
            NotifyStateChanged();
        }

        public void SetAutoFollowAudio(bool autoFollow)
        {
            lock (_stateLock)
            {
                _settings.AutoFollowAudio = autoFollow;
                if (!autoFollow) _captureOverrideId = null;
                _settingsStore.Save(_settings);
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
        }

        public void SetRestoreDefaultOnExit(bool restore)
        {
            lock (_stateLock)
            {
                _settings.RestoreDefaultOnExit = restore;
                _settingsStore.Save(_settings);
            }
            NotifyStateChanged();
        }

        public void SetLanguage(string languageCode)
        {
            string norm = AppLocalization.NormalizeCode(languageCode);
            lock (_stateLock)
            {
                _settings.Language = norm;
                _snapshot.Language = norm;
                AppLocalization.CurrentLanguage = norm;
                _settingsStore.Save(_settings);
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
            NotifyStateChanged();
        }

        public void SetDeviceEnabled(string deviceId, bool enabled)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            lock (_stateLock)
            {
                _settings.DeviceEnabled[deviceId] = enabled;
                if (!enabled && string.Equals(_settings.PreferredAnchorId, deviceId, StringComparison.OrdinalIgnoreCase))
                    _settings.PreferredAnchorId = "";
                _settingsStore.Save(_settings);
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
        }

        public void SetAllDevicesEnabled(bool enabled)
        {
            lock (_stateLock)
            {
                foreach (var dev in _snapshot.Devices)
                    _settings.DeviceEnabled[dev.Id] = enabled;
                if (!enabled) _settings.PreferredAnchorId = "";
                _settingsStore.Save(_settings);
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
        }

        public void SetPreferredAnchor(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            lock (_stateLock)
            {
                _settings.DeviceEnabled[deviceId] = true;
                _settings.PreferredAnchorId = deviceId;
                _captureOverrideId = null;
                _settingsStore.Save(_settings);
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
        }

        public void UseAutoAnchor()
        {
            lock (_stateLock)
            {
                _settings.PreferredAnchorId = "";
                _captureOverrideId = null;
                _settingsStore.Save(_settings);
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
        }

        public void SetDeviceDelayMs(string deviceId, int delayMs)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            int clamped = AppSettings.ClampDelay(delayMs);
            lock (_stateLock)
            {
                string anchorId = _snapshot.AnchorId;
                if (!string.IsNullOrEmpty(anchorId) && !string.Equals(anchorId, deviceId, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.PairDelaysMs[AppSettings.BuildPairKey(anchorId, deviceId)] = clamped;
                    _settingsStore.Save(_settings);
                }
                for (int i = 0; i < _snapshot.Devices.Count; i++)
                {
                    if (string.Equals(_snapshot.Devices[i].Id, deviceId, StringComparison.OrdinalIgnoreCase))
                        _snapshot.Devices[i].DelayMs = clamped;
                }
            }
            _wakeEvent.Set();
        }

        public void ResetCurrentPairDelaysToDefault()
        {
            lock (_stateLock)
            {
                string anchorId = _snapshot.AnchorId;
                if (!string.IsNullOrEmpty(anchorId))
                {
                    string prefix = anchorId + "->";
                    var toRemove = new List<string>();
                    foreach (var k in _settings.PairDelaysMs.Keys)
                    {
                        if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            toRemove.Add(k);
                    }
                    for (int i = 0; i < toRemove.Count; i++)
                        _settings.PairDelaysMs.Remove(toRemove[i]);
                    _settingsStore.Save(_settings);
                    _reconcileRequested = true;
                }
            }
            _wakeEvent.Set();
        }

        public void SetDeviceVolume(string deviceId, int percent)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            int clamped = Math.Max(0, Math.Min(100, percent));
            bool link;
            var targetIds = new List<string>();

            lock (_stateLock)
            {
                link = _settings.MasterVolumeLink;
                for (int i = 0; i < _snapshot.Devices.Count; i++)
                {
                    var d = _snapshot.Devices[i];
                    if (string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase) || (link && d.Enabled))
                    {
                        d.VolumePercent = clamped;
                        _volCache[d.Id] = new VolMuteState { IsMuted = d.IsMuted, VolumePercent = clamped };
                        targetIds.Add(d.Id);
                    }
                }
            }

            if (targetIds.Count == 0) targetIds.Add(deviceId);
            for (int i = 0; i < targetIds.Count; i++)
                CoreAudioInterop.SetEndpointVolume(targetIds[i], clamped, _appVolumeContext);

            NotifyStateChanged();
        }

        public void SetDeviceMute(string deviceId, bool muted)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            bool link;
            var ids = new List<string>();

            lock (_stateLock)
            {
                link = _settings.MasterVolumeLink;
                for (int i = 0; i < _snapshot.Devices.Count; i++)
                {
                    var d = _snapshot.Devices[i];
                    if (string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase) || (link && d.Enabled))
                    {
                        d.IsMuted = muted;
                        _volCache[d.Id] = new VolMuteState { IsMuted = muted, VolumePercent = d.VolumePercent };
                        ids.Add(d.Id);
                    }
                }
            }

            if (ids.Count == 0) ids.Add(deviceId);
            for (int i = 0; i < ids.Count; i++)
                CoreAudioInterop.SetEndpointMute(ids[i], muted, _appVolumeContext);

            NotifyStateChanged();
        }

        public void FollowExternalStreamDevice(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return;
            lock (_stateLock)
            {
                _settings.DeviceEnabled[deviceId] = true;
                _captureOverrideId = deviceId;
                _reconcileRequested = true;
            }
            _wakeEvent.Set();
        }

        public void RequestRescanAndRetry()
        {
            _resetCircuitsRequested = true;
            _reconcileRequested = true;
            _wakeEvent.Set();
        }

        private void WorkerLoop()
        {
            CoreAudioInterop.DisableStereoMixListenSafely();

            while (_running)
            {
                try
                {
                    RunSession();
                }
                catch (Exception ex)
                {
                    ErrorInfo err = PersianErrors.FromException(ex, "WorkerLoop");
                    AppLog.WriteError("WorkerLoop exception: " + ex);
                    PublishError(err);
                }

                if (_running)
                {
                    if (_stopEvent.WaitOne(450)) break;
                }
            }
        }

        private void RunSession()
        {
            var enumerator = (CoreAudioInterop.IMMDeviceEnumerator)(new CoreAudioInterop.MMDeviceEnumerator());
            var notifyClient = new DeviceNotificationClient(() =>
            {
                _reconcileRequested = true;
                try { _wakeEvent.Set(); } catch { }
            });
            bool notifyRegistered = false;

            CoreAudioInterop.IMMDevice captureDev = null;
            CoreAudioInterop.IAudioClient capAudioClient = null;
            CoreAudioInterop.IAudioCaptureClient capClient = null;
            AutoResetEvent capWakeEvent = null;
            IntPtr pMixFmt = IntPtr.Zero;

            var activeTargets = new Dictionary<string, RenderTarget>(StringComparer.OrdinalIgnoreCase);

            try
            {
                try
                {
                    if (enumerator.RegisterEndpointNotificationCallback(notifyClient) == 0)
                        notifyRegistered = true;
                }
                catch { }

                CaptureOriginalDefaultsOnce(enumerator);

                List<AudioDeviceInfo> discovered = EnumerateAllPlaybackEndpoints(enumerator);
                if (discovered.Count == 0)
                {
                    UpdateSnapshotNoDevices();
                    _wakeEvent.WaitOne(1000);
                    return;
                }

                AppSettings cfgCopy = CloneSettings();
                string curWinDefault = ReadWindowsDefaultId(enumerator);
                AnchorElectionResult election = SmartAnchorPolicy.Elect(discovered, cfgCopy.PreferredAnchorId, curWinDefault);
                string anchorId = election.AnchorId;

                HandleAllDisabledMuteSafety(discovered);
                anchorId = ApplySmartAnchorRoutingIfNeeded(discovered, anchorId, curWinDefault, election.Reason, cfgCopy, false);

                string desiredCaptureId = !string.IsNullOrEmpty(_captureOverrideId) ? _captureOverrideId : anchorId;
                if (string.IsNullOrEmpty(desiredCaptureId)) desiredCaptureId = curWinDefault;

                AudioFormatInfo srcFmt;
                string captureName;
                if (!TryOpenLoopbackCapture(enumerator, desiredCaptureId, out captureDev, out capAudioClient, out capClient, out capWakeEvent, out pMixFmt, out srcFmt, out captureName))
                {
                    _captureOverrideId = null;
                    _wakeEvent.WaitOne(700);
                    return;
                }

                // Open targets BEFORE starting loopback capture so opening latency never queues stale packets.
                ReconcileTargetsIncremental(enumerator, discovered, activeTargets, anchorId, desiredCaptureId, srcFmt, cfgCopy);
                SyncVolumeWatchers(enumerator, discovered);

                if (capAudioClient.Start() != 0) return;
                DrainAllQueuedCapturePackets(capClient);
                AppLog.Write("Loopback active on [" + captureName + "] " + srcFmt.Describe() + " Anchor=[" + anchorId + "]");

                PublishSnapshot(discovered, activeTargets, anchorId, desiredCaptureId, captureName, false, 0f, "", "");

                long lastSoundMs = _clock.ElapsedMilliseconds;
                long lastCapturePacketMs = lastSoundMs;
                long lastProbeMs = lastSoundMs;
                long lastUiTelemetryMs = lastSoundMs;
                bool hasHadSound = false;
                bool prevReceiving = false;
                float smoothedPeak = 0f;
                string nonAnchorExtId = "";
                string nonAnchorExtName = "";
                float[] capScratch = new float[srcFmt.SampleRate * srcFmt.Channels / 4];

                WaitHandle[] waitHandles = capWakeEvent != null
                    ? new WaitHandle[] { capWakeEvent, _wakeEvent, _stopEvent }
                    : new WaitHandle[] { _wakeEvent, _stopEvent };
                int waitMs = capWakeEvent != null ? 10 : 8;

                while (_running)
                {
                    int signaled = WaitHandle.WaitAny(waitHandles, waitMs);
                    if (!_running || signaled == waitHandles.Length - 1) break;

                    long nowMs = _clock.ElapsedMilliseconds;
                    cfgCopy = CloneSettings();
                    bool snapshotDirty = false;

                    if (_reconcileRequested || ShouldRetryAnyCircuit(activeTargets, nowMs))
                    {
                        _reconcileRequested = false;
                        bool resetCircuits = _resetCircuitsRequested;
                        _resetCircuitsRequested = false;

                        discovered = EnumerateAllPlaybackEndpoints(enumerator);
                        if (discovered.Count == 0)
                        {
                            UpdateSnapshotNoDevices();
                            break;
                        }

                        HandleAllDisabledMuteSafety(discovered);
                        string latestWinDef = ReadWindowsDefaultId(enumerator);
                        election = SmartAnchorPolicy.Elect(discovered, cfgCopy.PreferredAnchorId, latestWinDef);
                        anchorId = ApplySmartAnchorRoutingIfNeeded(discovered, election.AnchorId, latestWinDef, election.Reason, cfgCopy, resetCircuits);

                        string targetCaptureId = !string.IsNullOrEmpty(_captureOverrideId) ? _captureOverrideId : anchorId;
                        if (!string.Equals(targetCaptureId, desiredCaptureId, StringComparison.OrdinalIgnoreCase))
                        {
                            AppLog.Write("Capture source changed -> restarting loopback cleanly.");
                            break;
                        }

                        if (resetCircuits)
                        {
                            foreach (var rt in activeTargets.Values)
                            {
                                rt.CircuitState = TargetCircuitState.HalfOpenProbe;
                                rt.FailCount = 0;
                                rt.NextRetryTickMs = 0;
                            }
                        }

                        bool openedNew = ReconcileTargetsIncremental(enumerator, discovered, activeTargets, anchorId, desiredCaptureId, srcFmt, cfgCopy);
                        SyncVolumeWatchers(enumerator, discovered);
                        if (openedNew) DrainAllQueuedCapturePackets(capClient);
                        snapshotDirty = true;
                    }

                    if (nowMs - lastProbeMs >= 1200)
                    {
                        lastProbeMs = nowMs;
                        string extId, extName;
                        if (DetectNonAnchorExternalStream(enumerator, captureDev, desiredCaptureId, nowMs - lastSoundMs, hasHadSound, out extId, out extName))
                        {
                            nonAnchorExtId = extId;
                            nonAnchorExtName = extName;
                            if (cfgCopy.AutoFollowAudio && !string.IsNullOrEmpty(extId))
                            {
                                AppLog.Write("Auto-following active stream on [" + extName + "]");
                                _captureOverrideId = extId;
                                break;
                            }
                            snapshotDirty = true;
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(nonAnchorExtId))
                            {
                                nonAnchorExtId = "";
                                nonAnchorExtName = "";
                                snapshotDirty = true;
                            }
                            if (!string.IsNullOrEmpty(_captureOverrideId) && (!hasHadSound || (nowMs - lastSoundMs) >= 1500))
                            {
                                _captureOverrideId = null;
                                break;
                            }
                        }
                    }

                    bool gotActiveAudio = false;
                    float packetPeak = 0f;
                    int packetsProcessed;
                    if (!ProcessCapturePackets(capClient, discovered, activeTargets, anchorId, cfgCopy, srcFmt, ref capScratch, ref hasHadSound, ref lastSoundMs, nowMs, out gotActiveAudio, out packetPeak, out packetsProcessed, ref snapshotDirty))
                    {
                        break;
                    }

                    if (packetsProcessed > 0)
                        lastCapturePacketMs = nowMs;

                    bool mirrorActiveNow = cfgCopy.MirrorEnabled && !_suppressMirrorForCalibration;
                    bool keepAlive = mirrorActiveNow && (gotActiveAudio || (hasHadSound && (nowMs - lastSoundMs) < 3500));

                    if (!mirrorActiveNow || !keepAlive)
                    {
                        AudioDeviceInfo anchorObj = FindDevice(discovered, anchorId);
                        foreach (var rt in activeTargets.Values)
                        {
                            if (rt.IsStarted)
                            {
                                AudioDeviceInfo devInfo = FindDevice(discovered, rt.Id);
                                int dMs = SmartAnchorPolicy.ResolveEffectiveDelayMs(anchorObj, devInfo, cfgCopy);
                                rt.StopAndReset(dMs, srcFmt.SampleRate);
                            }
                        }
                    }
                    else if (packetsProcessed == 0 && activeTargets.Count > 0 && (nowMs - lastCapturePacketMs) >= 14)
                    {
                        // Pump zeros through DelayRing during brief silent pauses so the delayed tail finishes cleanly.
                        int silFrames = Math.Max(64, srcFmt.SampleRate / 100);
                        int silSamples = silFrames * srcFmt.Channels;
                        if (capScratch.Length < silSamples) capScratch = new float[silSamples];
                        Array.Clear(capScratch, 0, silSamples);
                        AudioDeviceInfo anchorObj = FindDevice(discovered, anchorId);
                        WritePacketToTargets(discovered, activeTargets, anchorObj, cfgCopy, capScratch, silFrames, srcFmt, false, nowMs, ref snapshotDirty);
                        lastCapturePacketMs = nowMs;
                    }

                    smoothedPeak = gotActiveAudio ? Math.Max(packetPeak, smoothedPeak * 0.7f) : smoothedPeak * 0.65f;
                    bool curReceiving = gotActiveAudio || (hasHadSound && (nowMs - lastSoundMs) < 1000);

                    if (snapshotDirty || curReceiving != prevReceiving || (curReceiving && (nowMs - lastUiTelemetryMs) >= 240))
                    {
                        prevReceiving = curReceiving;
                        lastUiTelemetryMs = nowMs;
                        PublishSnapshot(discovered, activeTargets, anchorId, desiredCaptureId, captureName, curReceiving, smoothedPeak, nonAnchorExtId, nonAnchorExtName);
                    }
                }
            }
            finally
            {
                ClearVolumeWatchers();
                foreach (var rt in activeTargets.Values) rt.Dispose();
                activeTargets.Clear();

                if (capAudioClient != null) { try { capAudioClient.Stop(); } catch { } }
                if (capClient != null) { try { Marshal.ReleaseComObject(capClient); } catch { } }
                if (capAudioClient != null) { try { Marshal.ReleaseComObject(capAudioClient); } catch { } }
                if (capWakeEvent != null) { try { capWakeEvent.Dispose(); } catch { } }
                if (captureDev != null) { try { Marshal.ReleaseComObject(captureDev); } catch { } }
                if (pMixFmt != IntPtr.Zero) Marshal.FreeCoTaskMem(pMixFmt);

                if (notifyRegistered)
                {
                    try { enumerator.UnregisterEndpointNotificationCallback(notifyClient); } catch { }
                }
                if (enumerator != null) { try { Marshal.ReleaseComObject(enumerator); } catch { } }
            }
        }

        private static string ReadWindowsDefaultId(CoreAudioInterop.IMMDeviceEnumerator enumerator)
        {
            string id = CoreAudioInterop.GetWindowsDefaultPlaybackId(enumerator, 1);
            if (string.IsNullOrEmpty(id))
                id = CoreAudioInterop.GetWindowsDefaultPlaybackId(enumerator, 0);
            return id ?? "";
        }

        private string ApplySmartAnchorRoutingIfNeeded(
            List<AudioDeviceInfo> discovered,
            string electedAnchorId,
            string curWinDefault,
            string reason,
            AppSettings cfgCopy,
            bool forceReset)
        {
            if (string.IsNullOrEmpty(electedAnchorId) ||
                string.Equals(electedAnchorId, curWinDefault, StringComparison.OrdinalIgnoreCase))
            {
                return electedAnchorId;
            }

            AudioDeviceInfo anchorInfo = FindDevice(discovered, electedAnchorId);
            AudioDeviceInfo curDefInfo = FindDevice(discovered, curWinDefault);
            bool curDefDisabled = curDefInfo != null && !curDefInfo.Enabled;

            // Even when mirroring is paused, switch Windows Default away if the user turned that speaker OFF.
            bool shouldSwitch = curDefDisabled ||
                (cfgCopy.MirrorEnabled && (forceReset ||
                 (anchorInfo != null && (anchorInfo.IsVirtual || anchorInfo.IsBluetooth || !string.IsNullOrEmpty(cfgCopy.PreferredAnchorId)))));

            if (shouldSwitch)
            {
                if (CoreAudioInterop.SetDefaultEndpoint(electedAnchorId, false))
                {
                    AppLog.Write("SmartAnchor switched Windows Default -> [" + (anchorInfo != null ? anchorInfo.Name : electedAnchorId) + "] reason=" + reason);
                    _lastAppliedAnchorId = electedAnchorId;
                    return electedAnchorId;
                }
            }
            return !string.IsNullOrEmpty(curWinDefault) ? curWinDefault : electedAnchorId;
        }

        private bool TryOpenLoopbackCapture(
            CoreAudioInterop.IMMDeviceEnumerator enumerator,
            string desiredCaptureId,
            out CoreAudioInterop.IMMDevice captureDev,
            out CoreAudioInterop.IAudioClient capAudioClient,
            out CoreAudioInterop.IAudioCaptureClient capClient,
            out AutoResetEvent capWakeEvent,
            out IntPtr pMixFmt,
            out AudioFormatInfo srcFmt,
            out string captureName)
        {
            captureDev = null;
            capAudioClient = null;
            capClient = null;
            capWakeEvent = null;
            pMixFmt = IntPtr.Zero;
            srcFmt = default(AudioFormatInfo);
            captureName = "";

            if (enumerator.GetDevice(desiredCaptureId, out captureDev) != 0 || captureDev == null)
            {
                string fallbackId = ReadWindowsDefaultId(enumerator);
                if (string.IsNullOrEmpty(fallbackId) || enumerator.GetDevice(fallbackId, out captureDev) != 0 || captureDev == null)
                    return false;
            }

            captureName = CoreAudioInterop.GetDeviceFriendlyName(captureDev);
            object acObj;
            Guid iidAC = CoreAudioInterop.IID_IAudioClient;
            int hrAct = captureDev.Activate(ref iidAC, CoreAudioInterop.CLSCTX_ALL, IntPtr.Zero, out acObj);
            if (hrAct != 0 || acObj == null)
            {
                ErrorInfo err = PersianErrors.FromHResult(hrAct, "CaptureActivate", captureName);
                AppLog.WriteError(err.TechnicalDetail);
                PublishError(err);
                return false;
            }
            capAudioClient = (CoreAudioInterop.IAudioClient)acObj;

            if (capAudioClient.GetMixFormat(out pMixFmt) != 0 || pMixFmt == IntPtr.Zero) return false;
            srcFmt = CoreAudioInterop.ParseWaveFormat(pMixFmt);
            if (srcFmt.Kind == SampleFormatKind.Unknown || srcFmt.SampleRate <= 0 || srcFmt.Channels <= 0)
            {
                PublishError(PersianErrors.FromHResult(unchecked((int)0x88890008), "UnsupportedMixFormat", captureName));
                return false;
            }

            uint capFlags = CoreAudioInterop.AUDCLNT_STREAMFLAGS_LOOPBACK | CoreAudioInterop.AUDCLNT_STREAMFLAGS_EVENTCALLBACK;
            int hrCapInit = capAudioClient.Initialize(0, capFlags, 1000000, 0, pMixFmt, IntPtr.Zero);
            bool needFallbackTimerLoopback = hrCapInit != 0;

            if (hrCapInit == 0)
            {
                capWakeEvent = new AutoResetEvent(false);
                if (capAudioClient.SetEventHandle(capWakeEvent.SafeWaitHandle.DangerousGetHandle()) != 0)
                {
                    capWakeEvent.Dispose();
                    capWakeEvent = null;
                    needFallbackTimerLoopback = true;
                }
            }

            if (needFallbackTimerLoopback)
            {
                Marshal.ReleaseComObject(capAudioClient);
                capAudioClient = null;
                if (captureDev.Activate(ref iidAC, CoreAudioInterop.CLSCTX_ALL, IntPtr.Zero, out acObj) != 0 || acObj == null)
                    return false;
                capAudioClient = (CoreAudioInterop.IAudioClient)acObj;
                hrCapInit = capAudioClient.Initialize(0, CoreAudioInterop.AUDCLNT_STREAMFLAGS_LOOPBACK, 1000000, 0, pMixFmt, IntPtr.Zero);
            }

            if (hrCapInit != 0)
            {
                ErrorInfo err = PersianErrors.FromHResult(hrCapInit, "LoopbackInit", captureName);
                AppLog.WriteError(err.TechnicalDetail);
                PublishError(err);
                return false;
            }

            object capSvcObj;
            Guid iidCap = CoreAudioInterop.IID_IAudioCaptureClient;
            if (capAudioClient.GetService(ref iidCap, out capSvcObj) != 0 || capSvcObj == null) return false;
            capClient = (CoreAudioInterop.IAudioCaptureClient)capSvcObj;
            return true;
        }

        private bool ProcessCapturePackets(
            CoreAudioInterop.IAudioCaptureClient capClient,
            List<AudioDeviceInfo> discovered,
            Dictionary<string, RenderTarget> activeTargets,
            string anchorId,
            AppSettings cfgCopy,
            AudioFormatInfo srcFmt,
            ref float[] capScratch,
            ref bool hasHadSound,
            ref long lastSoundMs,
            long nowMs,
            out bool gotActiveAudio,
            out float packetPeak,
            out int packetsProcessed,
            ref bool snapshotDirty)
        {
            gotActiveAudio = false;
            packetPeak = 0f;
            packetsProcessed = 0;

            uint pktFrames;
            int hrPkt = capClient.GetNextPacketSize(out pktFrames);
            if (hrPkt != 0)
            {
                AppLog.WriteError("GetNextPacketSize failed: 0x" + hrPkt.ToString("X8"));
                return false;
            }

            bool mirrorActive = cfgCopy.MirrorEnabled && !_suppressMirrorForCalibration;

            while (pktFrames > 0 && _running)
            {
                IntPtr pData;
                uint numFrames, flags;
                ulong devPos, qpcPos;
                int hrBuf = capClient.GetBuffer(out pData, out numFrames, out flags, out devPos, out qpcPos);
                if (hrBuf != 0) break;

                bool thisPacketActive = false;
                if (numFrames > 0)
                {
                    int totalSamples = (int)numFrames * srcFmt.Channels;
                    if (capScratch.Length < totalSamples)
                        capScratch = new float[totalSamples + 1024];

                    bool isSilent = (flags & CoreAudioInterop.AUDCLNT_BUFFERFLAGS_SILENT) != 0;
                    if (!isSilent && mirrorActive)
                    {
                        CoreAudioInterop.DecodeSamplesToFloat(pData, capScratch, (int)numFrames, srcFmt);
                        float localPeak = 0f;
                        for (int s = 0; s < totalSamples; s++)
                        {
                            float a = capScratch[s];
                            if (a < 0f) a = -a;
                            if (a > localPeak) localPeak = a;
                        }
                        if (localPeak > packetPeak) packetPeak = localPeak;
                        if (localPeak > 1e-6f)
                        {
                            thisPacketActive = true;
                            gotActiveAudio = true;
                            hasHadSound = true;
                            lastSoundMs = nowMs;
                        }
                    }
                    else
                    {
                        Array.Clear(capScratch, 0, totalSamples);
                    }

                    capClient.ReleaseBuffer(numFrames);

                    bool keepAlive = mirrorActive && (thisPacketActive || (hasHadSound && (nowMs - lastSoundMs) < 3500));
                    if (keepAlive && activeTargets.Count > 0)
                    {
                        AudioDeviceInfo anchorObj = FindDevice(discovered, anchorId);
                        WritePacketToTargets(discovered, activeTargets, anchorObj, cfgCopy, capScratch, (int)numFrames, srcFmt, thisPacketActive, nowMs, ref snapshotDirty);
                    }
                }
                else
                {
                    capClient.ReleaseBuffer(0);
                }

                packetsProcessed++;
                if (packetsProcessed > 12)
                {
                    DrainAllQueuedCapturePackets(capClient);
                    break;
                }
                if (capClient.GetNextPacketSize(out pktFrames) != 0) break;
            }
            return true;
        }

        private List<AudioDeviceInfo> EnumerateAllPlaybackEndpoints(CoreAudioInterop.IMMDeviceEnumerator enumerator)
        {
            var list = new List<AudioDeviceInfo>();
            CoreAudioInterop.IMMDeviceCollection col = null;
            try
            {
                if (enumerator.EnumAudioEndpoints(0, CoreAudioInterop.DEVICE_STATE_ACTIVE, out col) != 0 || col == null)
                    return list;

                uint count;
                col.GetCount(out count);
                AppSettings cfg = CloneSettings();

                for (uint i = 0; i < count; i++)
                {
                    CoreAudioInterop.IMMDevice dev = null;
                    try
                    {
                        col.Item(i, out dev);
                        if (dev == null) continue;
                        string id;
                        if (dev.GetId(out id) != 0 || string.IsNullOrEmpty(id)) continue;

                        EndpointMetadata meta = DeviceClassifier.InspectDevice(dev);
                        if (meta.IsFilteredHandsFree) continue;

                        bool isMuted;
                        int volPct;
                        CoreAudioInterop.ReadEndpointVolumeState(dev, out isMuted, out volPct);

                        lock (_stateLock)
                        {
                            _volCache[id] = new VolMuteState { IsMuted = isMuted, VolumePercent = volPct };
                        }

                        bool enabled = true;
                        bool storedEn;
                        if (cfg.DeviceEnabled.TryGetValue(id, out storedEn))
                            enabled = storedEn;

                        list.Add(new AudioDeviceInfo
                        {
                            Id = id,
                            Name = meta.FriendlyName,
                            Kind = meta.Kind,
                            IsBluetooth = meta.IsBluetooth,
                            IsHdmi = meta.IsHdmi,
                            IsVirtual = meta.IsVirtual,
                            Enabled = enabled,
                            IsMuted = isMuted,
                            VolumePercent = volPct,
                            RuntimeStatus = AppLocalization.T(cfg.Language, enabled ? "rt_ready_init" : "rt_off_init")
                        });
                    }
                    finally
                    {
                        if (dev != null) { try { Marshal.ReleaseComObject(dev); } catch { } }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.WriteError("EnumerateAllPlaybackEndpoints error: " + ex.Message);
            }
            finally
            {
                if (col != null) { try { Marshal.ReleaseComObject(col); } catch { } }
            }
            return list;
        }

        private bool ReconcileTargetsIncremental(
            CoreAudioInterop.IMMDeviceEnumerator enumerator,
            List<AudioDeviceInfo> discovered,
            Dictionary<string, RenderTarget> activeTargets,
            string anchorId,
            string captureSourceId,
            AudioFormatInfo srcFmt,
            AppSettings cfg)
        {
            bool openedAnyNew = false;
            long nowMs = _clock.ElapsedMilliseconds;
            AudioDeviceInfo anchorInfo = FindDevice(discovered, anchorId);

            var desiredSet = new Dictionary<string, AudioDeviceInfo>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < discovered.Count; i++)
            {
                AudioDeviceInfo info = discovered[i];
                info.IsAnchor = string.Equals(info.Id, anchorId, StringComparison.OrdinalIgnoreCase);
                info.IsCaptureSource = string.Equals(info.Id, captureSourceId, StringComparison.OrdinalIgnoreCase);
                info.DelayMs = SmartAnchorPolicy.ResolveEffectiveDelayMs(anchorInfo, info, cfg);
                if (cfg.MirrorEnabled && info.Enabled && !info.IsCaptureSource)
                    desiredSet[info.Id] = info;
            }

            var removeIds = new List<string>();
            foreach (var kv in activeTargets)
            {
                if (!desiredSet.ContainsKey(kv.Key))
                    removeIds.Add(kv.Key);
            }
            for (int i = 0; i < removeIds.Count; i++)
            {
                activeTargets[removeIds[i]].Dispose();
                activeTargets.Remove(removeIds[i]);
            }

            foreach (var kv in desiredSet)
            {
                AudioDeviceInfo info = kv.Value;
                RenderTarget existing;
                if (activeTargets.TryGetValue(info.Id, out existing))
                {
                    if (existing.CircuitState == TargetCircuitState.Closed && existing.AudioClient != null)
                        continue;
                    if (existing.CircuitState == TargetCircuitState.OpenBackoff && nowMs < existing.NextRetryTickMs)
                        continue;
                    existing.CircuitState = TargetCircuitState.HalfOpenProbe;
                }
                else
                {
                    existing = new RenderTarget
                    {
                        Id = info.Id,
                        Name = info.Name,
                        IsBluetooth = info.IsBluetooth,
                        CircuitState = TargetCircuitState.Closed
                    };
                    activeTargets[info.Id] = existing;
                }

                if (TryOpenRenderTarget(enumerator, info, srcFmt, existing, nowMs))
                    openedAnyNew = true;
            }

            return openedAnyNew;
        }

        private static bool TryOpenRenderTarget(
            CoreAudioInterop.IMMDeviceEnumerator enumerator,
            AudioDeviceInfo info,
            AudioFormatInfo srcFmt,
            RenderTarget rt,
            long nowMs)
        {
            rt.DisposeRenderResourcesOnly();

            CoreAudioInterop.IMMDevice dev = null;
            CoreAudioInterop.IAudioClient ac = null;
            CoreAudioInterop.IAudioRenderClient rc = null;

            try
            {
                if (enumerator.GetDevice(info.Id, out dev) != 0 || dev == null)
                {
                    TripCircuit(rt, unchecked((int)0x80070490), "GetDevice", info.Name, nowMs);
                    return false;
                }

                // 160 ms shared buffer gives high burst headroom while PI holds actual padding at ~15ms wired / ~55ms BT.
                AudioFormatInfo chosenFmt;
                uint bufFrames;
                int hr;
                string failStage;
                if (!CoreAudioInterop.TryOpenAudioRenderClient(
                        dev,
                        1600000,
                        srcFmt,
                        false,
                        out ac,
                        out rc,
                        out chosenFmt,
                        out bufFrames,
                        out hr,
                        out failStage))
                {
                    TripCircuit(rt, hr, failStage, info.Name, nowMs);
                    return false;
                }

                rt.Device = dev;
                rt.AudioClient = ac;
                rt.RenderClient = rc;
                rt.BufferFrames = bufFrames;
                rt.TargetFormat = chosenFmt;
                rt.DelayRing = new DelayRingBuffer(Math.Max(srcFmt.SampleRate, 48000), chosenFmt.Channels);
                rt.DelayRing.Reset((srcFmt.SampleRate * AppSettings.ClampDelay(info.DelayMs)) / 1000);
                rt.AppliedDelayMs = info.DelayMs;
                rt.Resampler = new ContinuousResampler(chosenFmt.Channels);
                rt.SyncController = new BufferSyncController(info.IsBluetooth, chosenFmt.SampleRate, (int)bufFrames);
                rt.OutputQueue = new AudioOutputQueue(Math.Max(chosenFmt.SampleRate / 2, 24000), chosenFmt.Channels);
                rt.EnsureScratchCapacity(srcFmt.SampleRate / 20, srcFmt.SampleRate);
                rt.IsStarted = false;
                rt.CircuitState = TargetCircuitState.Closed;
                rt.FailCount = 0;
                rt.LastError = null;
                rt.HadSuccessBefore = true;
                dev = null; ac = null; rc = null;

                AppLog.Write("Target ready [" + info.Name + "] fmt=" + chosenFmt.Describe() + " buf=" + bufFrames + " BT=" + info.IsBluetooth + " delayMs=" + info.DelayMs);
                return true;
            }
            catch (Exception ex)
            {
                rt.CircuitState = TargetCircuitState.OpenBackoff;
                rt.FailCount++;
                rt.NextRetryTickMs = nowMs + Math.Min(12000, 1500 * (1 << Math.Min(3, rt.FailCount - 1)));
                rt.LastError = PersianErrors.FromException(ex, "TargetOpen");
                return false;
            }
            finally
            {
                CoreAudioInterop.SafeReleaseComObject(rc);
                CoreAudioInterop.SafeReleaseComObject(ac);
                CoreAudioInterop.SafeReleaseComObject(dev);
            }
        }

        private static void TripCircuit(RenderTarget rt, int hr, string stage, string deviceName, long nowMs)
        {
            rt.CircuitState = TargetCircuitState.OpenBackoff;
            rt.FailCount++;
            int shift = Math.Min(3, Math.Max(0, rt.FailCount - 1));
            rt.NextRetryTickMs = nowMs + Math.Min(12000, 1500 * (1 << shift));
            rt.LastError = PersianErrors.FromHResult(hr, stage, deviceName);
            AppLog.WriteError("Circuit OpenBackoff [" + deviceName + "] stage=" + stage + " hr=" + rt.LastError.HResultHex + " retryIn=" + (rt.NextRetryTickMs - nowMs) + "ms");
        }

        private void WritePacketToTargets(
            List<AudioDeviceInfo> discovered,
            Dictionary<string, RenderTarget> activeTargets,
            AudioDeviceInfo anchorInfo,
            AppSettings cfg,
            float[] srcInterleaved,
            int srcFrames,
            AudioFormatInfo srcFmt,
            bool hasSignal,
            long nowMs,
            ref bool snapshotDirty)
        {
            int packetMs = Math.Max(1, (int)Math.Round(srcFrames * 1000.0 / Math.Max(8000, srcFmt.SampleRate)));

            foreach (var kv in activeTargets)
            {
                RenderTarget rt = kv.Value;
                if (rt.CircuitState != TargetCircuitState.Closed || rt.AudioClient == null) continue;

                try
                {
                    AudioDeviceInfo devInfo = FindDevice(discovered, rt.Id);
                    int delayMs = SmartAnchorPolicy.ResolveEffectiveDelayMs(anchorInfo, devInfo, cfg);
                    if (delayMs != rt.AppliedDelayMs)
                    {
                        rt.AppliedDelayMs = delayMs;
                        rt.DelayRing.SetDelayFrames((srcFmt.SampleRate * delayMs) / 1000, (srcFmt.SampleRate * 12) / 1000);
                    }

                    uint padding;
                    int hrPad = rt.AudioClient.GetCurrentPadding(out padding);
                    if (hrPad != 0)
                    {
                        TripCircuit(rt, hrPad, "GetCurrentPadding", rt.Name, nowMs);
                        rt.DisposeRenderResourcesOnly();
                        snapshotDirty = true;
                        continue;
                    }

                    rt.SyncController.AdaptToPacketMs(packetMs);
                    rt.EnsureScratchCapacity(srcFrames, srcFmt.SampleRate);

                    if (!rt.IsStarted)
                    {
                        int expectedOut = (int)Math.Round((double)srcFrames * rt.TargetFormat.SampleRate / Math.Max(8000, srcFmt.SampleRate));
                        int targetPre = Math.Max(0, rt.SyncController.TargetPaddingFrames - expectedOut);
                        uint preFrames = (uint)Math.Min(rt.BufferFrames / 2, targetPre);
                        if (padding == 0 && preFrames > 0)
                        {
                            IntPtr pPre;
                            if (rt.RenderClient.GetBuffer(preFrames, out pPre) == 0)
                                rt.RenderClient.ReleaseBuffer(preFrames, CoreAudioInterop.AUDCLNT_BUFFERFLAGS_SILENT);
                        }
                        int hrStart = rt.AudioClient.Start();
                        if (hrStart != 0)
                        {
                            TripCircuit(rt, hrStart, "AudioClientStart", rt.Name, nowMs);
                            rt.DisposeRenderResourcesOnly();
                            snapshotDirty = true;
                            continue;
                        }
                        rt.IsStarted = true;
                        rt.AudioClient.GetCurrentPadding(out padding);
                    }

                    double rateAdj = rt.SyncController.Step(padding, true, hasSignal, rt.OutputQueue.BufferedFrames, nowMs);
                    double totalRatio = ((double)rt.TargetFormat.SampleRate / srcFmt.SampleRate) * rateAdj;

                    ChannelMatrix.Convert(srcInterleaved, srcFrames, srcFmt.Channels, rt.ChannelScratch, rt.TargetFormat.Channels);
                    rt.DelayRing.WriteAndReadDelayed(rt.ChannelScratch, rt.DelayScratch, srcFrames);
                    int outFrames = rt.Resampler.Process(rt.DelayScratch, srcFrames, totalRatio, rt.ResampleScratch);
                    rt.OutputQueue.Enqueue(rt.ResampleScratch, outFrames);

                    uint totalBacklog = padding + (uint)rt.OutputQueue.BufferedFrames;
                    if (rt.SyncController.ShouldTrimExcessInput(totalBacklog) && rt.OutputQueue.BufferedFrames > 0)
                    {
                        int desiredExtra = Math.Max(0, rt.SyncController.TargetPaddingFrames - (int)padding);
                        int excess = rt.OutputQueue.BufferedFrames - desiredExtra;
                        if (excess > 0) rt.OutputQueue.DropFrames(excess);
                    }

                    uint avail = rt.BufferFrames > padding ? (rt.BufferFrames - padding) : 0;
                    int toWrite = Math.Min(rt.OutputQueue.BufferedFrames, (int)avail);
                    if (toWrite > 0)
                    {
                        int pulled = rt.OutputQueue.Dequeue(rt.EncodeScratch, toWrite);
                        if (pulled > 0)
                        {
                            IntPtr pOut;
                            int hrBuf = rt.RenderClient.GetBuffer((uint)pulled, out pOut);
                            if (hrBuf == 0)
                            {
                                CoreAudioInterop.EncodeFloatToBuffer(rt.EncodeScratch, pulled, rt.TargetFormat.Channels, rt.TargetFormat, pOut);
                                rt.RenderClient.ReleaseBuffer((uint)pulled, 0);
                            }
                            else
                            {
                                TripCircuit(rt, hrBuf, "RenderGetBuffer", rt.Name, nowMs);
                                rt.DisposeRenderResourcesOnly();
                                snapshotDirty = true;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    rt.CircuitState = TargetCircuitState.OpenBackoff;
                    rt.FailCount++;
                    rt.NextRetryTickMs = nowMs + 2000;
                    rt.LastError = PersianErrors.FromException(ex, "WritePacket");
                    rt.DisposeRenderResourcesOnly();
                    snapshotDirty = true;
                }
            }
        }

        private static void DrainAllQueuedCapturePackets(CoreAudioInterop.IAudioCaptureClient capClient)
        {
            try
            {
                uint pkt;
                int guard = 0;
                while (guard++ < 48 && capClient.GetNextPacketSize(out pkt) == 0 && pkt > 0)
                {
                    IntPtr pData;
                    uint nf, fl;
                    ulong dp, qp;
                    if (capClient.GetBuffer(out pData, out nf, out fl, out dp, out qp) != 0) break;
                    capClient.ReleaseBuffer(nf);
                }
            }
            catch { }
        }

        private bool DetectNonAnchorExternalStream(
            CoreAudioInterop.IMMDeviceEnumerator enumerator,
            CoreAudioInterop.IMMDevice captureDev,
            string curCaptureId,
            long msSinceSound,
            bool hasHadSound,
            out string altId,
            out string altName)
        {
            altId = "";
            altName = "";
            if (hasHadSound && msSinceSound < 1200) return false;

            float curPeak;
            bool curHasExt = CoreAudioInterop.HasExternalActiveSession(captureDev, _selfPid, out curPeak);
            if (curHasExt && curPeak > 1e-4f) return false;

            CoreAudioInterop.IMMDeviceCollection col = null;
            try
            {
                if (enumerator.EnumAudioEndpoints(0, CoreAudioInterop.DEVICE_STATE_ACTIVE, out col) != 0 || col == null)
                    return false;
                uint count;
                col.GetCount(out count);
                float bestPeak = 0f;
                for (uint i = 0; i < count; i++)
                {
                    CoreAudioInterop.IMMDevice dev = null;
                    try
                    {
                        col.Item(i, out dev);
                        if (dev == null) continue;
                        string id;
                        if (dev.GetId(out id) != 0 || string.IsNullOrEmpty(id)) continue;
                        if (string.Equals(id, curCaptureId, StringComparison.OrdinalIgnoreCase)) continue;
                        EndpointMetadata meta = DeviceClassifier.InspectDevice(dev);
                        if (meta.IsFilteredHandsFree) continue;

                        float peak;
                        if (CoreAudioInterop.HasExternalActiveSession(dev, _selfPid, out peak) && peak > 1e-4f && peak > bestPeak)
                        {
                            bestPeak = peak;
                            altId = id;
                            altName = meta.FriendlyName;
                        }
                    }
                    finally
                    {
                        if (dev != null) { try { Marshal.ReleaseComObject(dev); } catch { } }
                    }
                }
                return !string.IsNullOrEmpty(altId);
            }
            catch { return false; }
            finally
            {
                if (col != null) { try { Marshal.ReleaseComObject(col); } catch { } }
            }
        }

        private void SyncVolumeWatchers(CoreAudioInterop.IMMDeviceEnumerator enumerator, List<AudioDeviceInfo> devices)
        {
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < devices.Count; i++) wanted.Add(devices[i].Id);

            var stale = new List<string>();
            foreach (var k in _volWatchers.Keys)
            {
                if (!wanted.Contains(k)) stale.Add(k);
            }
            for (int i = 0; i < stale.Count; i++)
            {
                _volWatchers[stale[i]].Dispose();
                _volWatchers.Remove(stale[i]);
            }

            for (int i = 0; i < devices.Count; i++)
            {
                string id = devices[i].Id;
                if (_volWatchers.ContainsKey(id)) continue;
                CoreAudioInterop.IMMDevice dev = null;
                try
                {
                    if (enumerator.GetDevice(id, out dev) == 0 && dev != null)
                    {
                        var watcher = new EndpointVolumeWatcher(dev, id, _appVolumeContext, OnExternalEndpointVolumeChanged);
                        _volWatchers[id] = watcher;
                    }
                }
                finally
                {
                    if (dev != null) { try { Marshal.ReleaseComObject(dev); } catch { } }
                }
            }
        }

        private void ClearVolumeWatchers()
        {
            foreach (var w in _volWatchers.Values) w.Dispose();
            _volWatchers.Clear();
        }

        private void OnExternalEndpointVolumeChanged(string deviceId, bool isMuted, int volPercent)
        {
            bool masterLink = false;
            var linkTargets = new List<string>();
            lock (_stateLock)
            {
                masterLink = _settings.MasterVolumeLink;
                _volCache[deviceId] = new VolMuteState { IsMuted = isMuted, VolumePercent = volPercent };
                bool changedAny = false;
                for (int i = 0; i < _snapshot.Devices.Count; i++)
                {
                    var d = _snapshot.Devices[i];
                    if (string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        d.IsMuted = isMuted;
                        d.VolumePercent = volPercent;
                        changedAny = true;
                    }
                }
                if (masterLink && changedAny)
                {
                    for (int i = 0; i < _snapshot.Devices.Count; i++)
                    {
                        var d = _snapshot.Devices[i];
                        if (d.Enabled && !string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase))
                        {
                            d.VolumePercent = volPercent;
                            d.IsMuted = isMuted;
                            _volCache[d.Id] = new VolMuteState { IsMuted = isMuted, VolumePercent = volPercent };
                            linkTargets.Add(d.Id);
                        }
                    }
                }
            }

            if (masterLink)
            {
                for (int i = 0; i < linkTargets.Count; i++)
                {
                    CoreAudioInterop.SetEndpointVolume(linkTargets[i], volPercent, _appVolumeContext);
                    CoreAudioInterop.SetEndpointMute(linkTargets[i], isMuted, _appVolumeContext);
                }
            }

            NotifyStateChanged();
        }

        private void HandleAllDisabledMuteSafety(List<AudioDeviceInfo> discovered)
        {
            int enabledCount = 0;
            for (int i = 0; i < discovered.Count; i++)
                if (discovered[i].Enabled) enabledCount++;

            if (enabledCount == 0 && _autoMutedIds.Count == 0 && discovered.Count > 0)
            {
                for (int i = 0; i < discovered.Count; i++)
                {
                    AudioDeviceInfo d = discovered[i];
                    if (!d.IsMuted && CoreAudioInterop.SetEndpointMute(d.Id, true, _appVolumeContext))
                    {
                        _autoMutedIds.Add(d.Id);
                        d.IsMuted = true;
                        lock (_stateLock)
                        {
                            _volCache[d.Id] = new VolMuteState { IsMuted = true, VolumePercent = d.VolumePercent };
                        }
                    }
                }
            }
            else if (enabledCount > 0 && _autoMutedIds.Count > 0)
            {
                for (int i = 0; i < _autoMutedIds.Count; i++)
                {
                    string id = _autoMutedIds[i];
                    CoreAudioInterop.SetEndpointMute(id, false, _appVolumeContext);
                    AudioDeviceInfo d = FindDevice(discovered, id);
                    if (d != null)
                    {
                        d.IsMuted = false;
                        lock (_stateLock)
                        {
                            _volCache[d.Id] = new VolMuteState { IsMuted = false, VolumePercent = d.VolumePercent };
                        }
                    }
                }
                _autoMutedIds.Clear();
            }
        }

        private void CaptureOriginalDefaultsOnce(CoreAudioInterop.IMMDeviceEnumerator enumerator)
        {
            if (_capturedOriginalDefaults) return;
            _originalDefaultConsoleId = CoreAudioInterop.GetWindowsDefaultPlaybackId(enumerator, 0);
            _originalDefaultMultimediaId = CoreAudioInterop.GetWindowsDefaultPlaybackId(enumerator, 1);
            _capturedOriginalDefaults = true;
        }

        private void RestoreOriginalDefaultsIfNeeded()
        {
            if (_autoMutedIds.Count > 0)
            {
                for (int i = 0; i < _autoMutedIds.Count; i++)
                    CoreAudioInterop.SetEndpointMute(_autoMutedIds[i], false, _appVolumeContext);
                _autoMutedIds.Clear();
            }

            bool restore;
            lock (_stateLock) restore = _settings.RestoreDefaultOnExit;
            if (!restore || !_capturedOriginalDefaults) return;

            CoreAudioInterop.IMMDeviceEnumerator en = null;
            try
            {
                en = (CoreAudioInterop.IMMDeviceEnumerator)(new CoreAudioInterop.MMDeviceEnumerator());
                RestoreRoleIfChanged(en, 1, _originalDefaultMultimediaId);
                RestoreRoleIfChanged(en, 0, _originalDefaultConsoleId);
            }
            catch { }
            finally
            {
                if (en != null) { try { Marshal.ReleaseComObject(en); } catch { } }
            }
        }

        private void RestoreRoleIfChanged(CoreAudioInterop.IMMDeviceEnumerator en, int role, string originalId)
        {
            if (string.IsNullOrEmpty(originalId) || string.IsNullOrEmpty(_lastAppliedAnchorId)) return;
            string curId = CoreAudioInterop.GetWindowsDefaultPlaybackId(en, role);
            if (!string.Equals(curId, originalId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(curId, _lastAppliedAnchorId, StringComparison.OrdinalIgnoreCase))
            {
                CoreAudioInterop.IMMDevice origDev;
                int state;
                if (en.GetDevice(originalId, out origDev) == 0 && origDev != null)
                {
                    if (origDev.GetState(out state) == 0 && state == CoreAudioInterop.DEVICE_STATE_ACTIVE)
                    {
                        CoreAudioInterop.SetDefaultEndpointForRole(originalId, role);
                        AppLog.Write("Restored original Windows Default role=" + role + " on exit.");
                    }
                    Marshal.ReleaseComObject(origDev);
                }
            }
        }

        private static bool ShouldRetryAnyCircuit(Dictionary<string, RenderTarget> targets, long nowMs)
        {
            foreach (var rt in targets.Values)
            {
                if (rt.CircuitState == TargetCircuitState.OpenBackoff && nowMs >= rt.NextRetryTickMs)
                    return true;
            }
            return false;
        }

        private void PublishSnapshot(
            List<AudioDeviceInfo> discovered,
            Dictionary<string, RenderTarget> activeTargets,
            string anchorId,
            string captureId,
            string captureName,
            bool isReceiving,
            float peakLevel,
            string nonAnchorExtId,
            string nonAnchorExtName)
        {
            AppSettings cfg;
            lock (_stateLock)
            {
                cfg = CloneSettingsUnsafe();
            }

            AudioDeviceInfo anchorObj = FindDevice(discovered, anchorId);
            AudioDeviceInfo captureObj = FindDevice(discovered, captureId);
            int activeCount = 0;
            int enabledCount = 0;
            bool anyCircuitOpen = false;
            bool hasEnabledBluetooth = false;
            ErrorInfo firstErr = null;
            var warnList = new List<string>();
            var publishedDevices = new List<AudioDeviceInfo>(discovered.Count);

            for (int i = 0; i < discovered.Count; i++)
            {
                AudioDeviceInfo d = discovered[i].Clone();
                bool storedEn;
                if (cfg.DeviceEnabled.TryGetValue(d.Id, out storedEn))
                    d.Enabled = storedEn;

                lock (_stateLock)
                {
                    VolMuteState vms;
                    if (_volCache.TryGetValue(d.Id, out vms))
                    {
                        d.IsMuted = vms.IsMuted;
                        d.VolumePercent = vms.VolumePercent;
                    }
                }

                d.IsAnchor = string.Equals(d.Id, anchorId, StringComparison.OrdinalIgnoreCase);
                d.IsCaptureSource = string.Equals(d.Id, captureId, StringComparison.OrdinalIgnoreCase);
                d.DelayMs = SmartAnchorPolicy.ResolveEffectiveDelayMs(anchorObj, d, cfg);
                if (d.Enabled)
                {
                    enabledCount++;
                    if (d.IsBluetooth) hasEnabledBluetooth = true;
                }

                if (!d.Enabled)
                {
                    d.RuntimeStatus = AppLocalization.T(cfg.Language, "rt_disabled");
                    publishedDevices.Add(d);
                    continue;
                }

                if (d.IsCaptureSource)
                {
                    d.CurrentPaddingMs = 0;
                    d.TargetPaddingMs = 0;
                    d.CircuitState = TargetCircuitState.Closed;
                    if (d.IsMuted || d.VolumePercent == 0)
                        d.RuntimeStatus = AppLocalization.T(cfg.Language, d.IsMuted ? "rt_anchor_muted" : "rt_anchor_vol0");
                    else
                        d.RuntimeStatus = AppLocalization.T(cfg.Language, isReceiving ? "rt_anchor_live" : "rt_anchor_ready");
                    publishedDevices.Add(d);
                    continue;
                }

                RenderTarget rt;
                if (activeTargets.TryGetValue(d.Id, out rt))
                {
                    d.CircuitState = rt.CircuitState;
                    d.FormatDescription = rt.TargetFormat.SampleRate > 0 ? rt.TargetFormat.Describe() : "";
                    if (rt.SyncController != null)
                    {
                        d.TargetPaddingMs = rt.SyncController.TargetPaddingMs;
                        d.UnderrunCount = rt.SyncController.UnderrunCount;
                        d.DriftPpm = Math.Round((rt.SyncController.CurrentRateAdjustment - 1.0) * 1000000.0);
                    }

                    if (rt.CircuitState == TargetCircuitState.Closed && rt.AudioClient != null)
                    {
                        activeCount++;
                        if (rt.TargetFormat.SampleRate > 0)
                        {
                            try
                            {
                                uint pad;
                                if (rt.AudioClient.GetCurrentPadding(out pad) == 0)
                                    d.CurrentPaddingMs = (int)Math.Round(pad * 1000.0 / rt.TargetFormat.SampleRate);
                            }
                            catch { }
                        }

                        if (d.IsMuted) d.RuntimeStatus = AppLocalization.T(cfg.Language, "rt_conn_muted");
                        else if (d.VolumePercent == 0) d.RuntimeStatus = AppLocalization.T(cfg.Language, "rt_conn_vol0");
                        else d.RuntimeStatus = AppLocalization.T(cfg.Language, isReceiving ? "rt_conn_live" : "rt_conn_ready");
                    }
                    else
                    {
                        anyCircuitOpen = true;
                        if (rt.LastError != null)
                        {
                            if (firstErr == null) firstErr = rt.LastError;
                            d.LastErrorSummary = rt.LastError.TitleFa;
                            d.RuntimeStatus = AppLocalization.F(cfg.Language, "rt_err_retry_fmt", rt.LastError.HResultHex);
                            warnList.Add(d.Name);
                        }
                        else
                        {
                            d.RuntimeStatus = AppLocalization.T(cfg.Language, "rt_reconnecting");
                        }
                    }
                }
                else
                {
                    d.RuntimeStatus = AppLocalization.T(cfg.Language, cfg.MirrorEnabled ? "rt_waiting" : "rt_paused_temp");
                }

                publishedDevices.Add(d);
            }

            EngineState st;
            if (!cfg.MirrorEnabled || enabledCount == 0)
                st = EngineState.Paused;
            else if (anyCircuitOpen)
                st = EngineState.Degraded;
            else if (isReceiving)
                st = EngineState.ActiveSyncing;
            else
                st = EngineState.IdleReady;

            string anchorName = anchorObj != null ? anchorObj.Name : captureName;
            string sep = AppLocalization.IsRtl(cfg.Language) ? "، " : ", ";
            string warningMsg = warnList.Count > 0 ? AppLocalization.F(cfg.Language, "eng_conn_issue_fmt", string.Join(sep, warnList.ToArray())) : "";
            string anchorWarn = SmartAnchorPolicy.BuildBluetoothSyncWarning(cfg.MirrorEnabled, hasEnabledBluetooth, anchorObj, captureObj);

            lock (_stateLock)
            {
                _snapshot.State = st;
                _snapshot.AnchorId = anchorId;
                _snapshot.AnchorName = anchorName;
                _snapshot.CaptureSourceId = captureId;
                _snapshot.CaptureSourceName = captureName;
                _snapshot.IsReceivingAudio = isReceiving;
                _snapshot.PeakLevel = peakLevel;
                _snapshot.ActiveRenderCount = activeCount;
                _snapshot.EnabledSpeakerCount = enabledCount;
                _snapshot.NonAnchorStreamDeviceId = nonAnchorExtId;
                _snapshot.NonAnchorStreamDeviceName = nonAnchorExtName;
                _snapshot.AnchorWarningMessage = anchorWarn;
                _snapshot.WarningMessage = warningMsg;
                _snapshot.Language = cfg.Language;
                _snapshot.LastErrorInfo = firstErr;
                _snapshot.Devices = publishedDevices;
            }

            NotifyStateChanged();
        }

        private void UpdateSnapshotNoDevices()
        {
            lock (_stateLock)
            {
                _snapshot.State = EngineState.IdleReady;
                _snapshot.AnchorId = "";
                _snapshot.AnchorName = "";
                _snapshot.CaptureSourceId = "";
                _snapshot.CaptureSourceName = "";
                _snapshot.ActiveRenderCount = 0;
                _snapshot.EnabledSpeakerCount = 0;
                _snapshot.IsReceivingAudio = false;
                _snapshot.PeakLevel = 0f;
                _snapshot.AnchorWarningMessage = "";
                _snapshot.Devices = new List<AudioDeviceInfo>();
                _snapshot.Language = _settings.Language;
                _snapshot.WarningMessage = AppLocalization.T(_settings.Language, "eng_no_devices");
            }
            NotifyStateChanged();
        }

        private void PublishError(ErrorInfo err)
        {
            lock (_stateLock)
            {
                _snapshot.State = EngineState.Error;
                _snapshot.LastErrorInfo = err;
                _snapshot.WarningMessage = err != null ? err.TitleFa : "";
            }
            NotifyStateChanged();
        }

        private AppSettings CloneSettings()
        {
            lock (_stateLock)
            {
                return CloneSettingsUnsafe();
            }
        }

        private AppSettings CloneSettingsUnsafe()
        {
            return new AppSettings
            {
                SchemaVersion = _settings.SchemaVersion,
                MirrorEnabled = _settings.MirrorEnabled,
                AutoFollowAudio = _settings.AutoFollowAudio,
                MasterVolumeLink = _settings.MasterVolumeLink,
                RestoreDefaultOnExit = _settings.RestoreDefaultOnExit,
                PreferredAnchorId = _settings.PreferredAnchorId,
                Language = _settings.Language,
                DeviceEnabled = new Dictionary<string, bool>(_settings.DeviceEnabled, StringComparer.OrdinalIgnoreCase),
                PairDelaysMs = new Dictionary<string, int>(_settings.PairDelaysMs, StringComparer.OrdinalIgnoreCase)
            };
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

        private void NotifyStateChanged()
        {
            Action cb = StateChanged;
            if (cb != null) cb();
        }

        public void Dispose()
        {
            Stop();
            if (Calibration != null) Calibration.Dispose();
            try { _wakeEvent.Dispose(); } catch { }
            try { _stopEvent.Dispose(); } catch { }
        }
    }
}
