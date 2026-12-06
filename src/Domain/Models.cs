using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace MultiSpeakerSync.Domain
{
    public enum SampleFormatKind
    {
        Unknown = 0,
        Float32 = 1,
        Pcm16 = 2,
        Pcm24 = 3,
        Pcm24In32 = 4,
        Pcm32 = 5
    }

    public enum DeviceKind
    {
        InternalSpeaker = 0,
        WiredHeadphones = 1,
        Bluetooth = 2,
        HdmiDisplay = 3,
        UsbAudio = 4,
        VirtualBus = 5,
        Other = 6
    }

    public enum EngineState
    {
        Initializing = 0,
        IdleReady = 1,
        ActiveSyncing = 2,
        Paused = 3,
        Degraded = 4,
        Error = 5
    }

    public enum TargetCircuitState
    {
        Closed = 0,
        OpenBackoff = 1,
        HalfOpenProbe = 2
    }

    public struct AudioFormatInfo
    {
        public int SampleRate;
        public int Channels;
        public int BitsPerSample;
        public int ValidBitsPerSample;
        public int BlockAlign;
        public uint ChannelMask;
        public SampleFormatKind Kind;

        public string Describe()
        {
            return string.Format("{0}Hz/{1}ch/{2}b({3})", SampleRate, Channels, BitsPerSample, Kind);
        }
    }

    public class AudioDeviceInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public DeviceKind Kind { get; set; }
        public bool IsBluetooth { get; set; }
        public bool IsHdmi { get; set; }
        public bool IsVirtual { get; set; }
        public bool Enabled { get; set; }
        public bool IsAnchor { get; set; }
        public bool IsCaptureSource { get; set; }
        public bool IsMuted { get; set; }
        public int VolumePercent { get; set; }
        public int DelayMs { get; set; }
        public int CurrentPaddingMs { get; set; }
        public int TargetPaddingMs { get; set; }
        public int UnderrunCount { get; set; }
        public double DriftPpm { get; set; }
        public string FormatDescription { get; set; }
        public TargetCircuitState CircuitState { get; set; }
        public string RuntimeStatus { get; set; }
        public string LastErrorSummary { get; set; }

        public AudioDeviceInfo()
        {
            Id = "";
            Name = "";
            FormatDescription = "";
            RuntimeStatus = "";
            LastErrorSummary = "";
        }

        public AudioDeviceInfo Clone()
        {
            return new AudioDeviceInfo
            {
                Id = Id,
                Name = Name,
                Kind = Kind,
                IsBluetooth = IsBluetooth,
                IsHdmi = IsHdmi,
                IsVirtual = IsVirtual,
                Enabled = Enabled,
                IsAnchor = IsAnchor,
                IsCaptureSource = IsCaptureSource,
                IsMuted = IsMuted,
                VolumePercent = VolumePercent,
                DelayMs = DelayMs,
                CurrentPaddingMs = CurrentPaddingMs,
                TargetPaddingMs = TargetPaddingMs,
                UnderrunCount = UnderrunCount,
                DriftPpm = DriftPpm,
                FormatDescription = FormatDescription,
                CircuitState = CircuitState,
                RuntimeStatus = RuntimeStatus,
                LastErrorSummary = LastErrorSummary
            };
        }
    }

    public class ErrorInfo
    {
        public string Code { get; set; }
        public string HResultHex { get; set; }
        public string TitleFa { get; set; }
        public string MessageFa { get; set; }
        public string ActionFa { get; set; }
        public string TechnicalDetail { get; set; }
        public string TraceId { get; set; }
        public DateTime TimestampUtc { get; set; }

        public ErrorInfo()
        {
            Code = "";
            HResultHex = "";
            TitleFa = "";
            MessageFa = "";
            ActionFa = "";
            TechnicalDetail = "";
            TraceId = "";
            TimestampUtc = DateTime.UtcNow;
        }
    }

    public class DiagnosticSnapshot
    {
        public EngineState State { get; set; }
        public string AnchorId { get; set; }
        public string AnchorName { get; set; }
        public string CaptureSourceId { get; set; }
        public string CaptureSourceName { get; set; }
        public bool IsReceivingAudio { get; set; }
        public float PeakLevel { get; set; }
        public bool MirrorEnabled { get; set; }
        public bool MasterVolumeLink { get; set; }
        public bool AutoFollowAudio { get; set; }
        public bool RestoreDefaultOnExit { get; set; }
        public int ActiveRenderCount { get; set; }
        public int EnabledSpeakerCount { get; set; }
        public string NonAnchorStreamDeviceId { get; set; }
        public string NonAnchorStreamDeviceName { get; set; }
        public string AnchorWarningMessage { get; set; }
        public string WarningMessage { get; set; }
        public string Language { get; set; }
        public ErrorInfo LastErrorInfo { get; set; }
        public List<AudioDeviceInfo> Devices { get; set; }

        public DiagnosticSnapshot()
        {
            AnchorId = "";
            AnchorName = "";
            CaptureSourceId = "";
            CaptureSourceName = "";
            NonAnchorStreamDeviceId = "";
            NonAnchorStreamDeviceName = "";
            AnchorWarningMessage = "";
            WarningMessage = "";
            Language = AppLocalization.DefaultLanguage;
            Devices = new List<AudioDeviceInfo>();
        }
    }

    [DataContract]
    public class AppSettings
    {
        public const int CurrentSchemaVersion = 2;
        public const int MinDelayMs = 0;
        public const int MaxDelayMs = 500;
        public const int DefaultBluetoothSyncDelayMs = 170;

        [DataMember] public int SchemaVersion { get; set; }
        [DataMember] public bool MirrorEnabled { get; set; }
        [DataMember] public bool AutoFollowAudio { get; set; }
        [DataMember] public bool MasterVolumeLink { get; set; }
        [DataMember] public bool RestoreDefaultOnExit { get; set; }
        [DataMember] public string PreferredAnchorId { get; set; }
        [DataMember] public string Language { get; set; }
        [DataMember] public Dictionary<string, bool> DeviceEnabled { get; set; }
        [DataMember] public Dictionary<string, int> PairDelaysMs { get; set; }

        public AppSettings()
        {
            SchemaVersion = CurrentSchemaVersion;
            MirrorEnabled = true;
            AutoFollowAudio = true;
            MasterVolumeLink = false;
            RestoreDefaultOnExit = true;
            PreferredAnchorId = "";
            Language = AppLocalization.DefaultLanguage;
            DeviceEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            PairDelaysMs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        public void Normalize()
        {
            SchemaVersion = CurrentSchemaVersion;
            if (PreferredAnchorId == null) PreferredAnchorId = "";
            Language = AppLocalization.NormalizeCode(Language);
            if (DeviceEnabled == null)
                DeviceEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            else
                DeviceEnabled = new Dictionary<string, bool>(DeviceEnabled, StringComparer.OrdinalIgnoreCase);

            var cleanDelays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (PairDelaysMs != null)
            {
                foreach (var kv in PairDelaysMs)
                {
                    if (!string.IsNullOrEmpty(kv.Key))
                        cleanDelays[kv.Key] = ClampDelay(kv.Value);
                }
            }
            PairDelaysMs = cleanDelays;
        }

        public static int ClampDelay(int ms)
        {
            if (ms < MinDelayMs) return MinDelayMs;
            if (ms > MaxDelayMs) return MaxDelayMs;
            return ms;
        }

        public static string BuildPairKey(string anchorId, string targetId)
        {
            return (anchorId ?? "") + "->" + (targetId ?? "");
        }
    }
}
