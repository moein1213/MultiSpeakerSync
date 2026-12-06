using System;
using System.Runtime.InteropServices;
using MultiSpeakerSync.Domain;

namespace MultiSpeakerSync.Infrastructure
{
    public static class CoreAudioInterop
    {
        public const int CLSCTX_ALL = 23;
        public const int DEVICE_STATE_ACTIVE = 0x00000001;

        public const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        public const uint AUDCLNT_STREAMFLAGS_EVENTCALLBACK = 0x00040000;
        public const uint AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM = 0x80000000;
        public const uint AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000;
        public const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x2;

        public static readonly Guid KSDATAFORMAT_SUBTYPE_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");
        public static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00aa00389b71");

        public static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        public static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        public static readonly Guid IID_IAudioRenderClient = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
        public static readonly Guid IID_IAudioClock = new Guid("CD63314F-3FBA-4a1b-812C-EF96358728E7");
        public static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        public static readonly Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        public static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        public static readonly Guid PKEY_GUID_DEVPROP = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
        public static readonly Guid PKEY_GUID_ENDPOINT_DEVID = new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc");
        public static readonly Guid PKEY_GUID_FORMFACTOR = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e");

        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PROPVARIANT pvar);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        public class MMDeviceEnumerator { }

        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
        public class PolicyConfigClient { }

        [ComImport, Guid("294935CE-F637-4E7C-A41B-AB255460B862")]
        public class PolicyConfigVistaClient { }

        [Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMNotificationClient
        {
            void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, int dwNewState);
            void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
            void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
            void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string pwstrDefaultDeviceId);
            void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, PROPERTYKEY key);
        }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient pClient);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient pClient);
        }

        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint pcDevices);
            [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            [PreserveSig] int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            [PreserveSig] int GetState(out int pdwState);
        }

        [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint cProps);
            [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        }

        [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioClient
        {
            [PreserveSig] int Initialize(int ShareMode, uint StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
            [PreserveSig] int GetBufferSize(out uint pNumBufferFrames);
            [PreserveSig] int GetStreamLatency(out long phnsLatency);
            [PreserveSig] int GetCurrentPadding(out uint pNumPaddingFrames);
            [PreserveSig] int IsFormatSupported(int ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr ppDeviceFormat);
            [PreserveSig] int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr eventHandle);
            [PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            [PreserveSig] int ReleaseBuffer(uint NumFramesRead);
            [PreserveSig] int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }

        [Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioRenderClient
        {
            [PreserveSig] int GetBuffer(uint NumFramesRequested, out IntPtr ppData);
            [PreserveSig] int ReleaseBuffer(uint NumFramesWritten, uint dwFlags);
        }

        [Guid("CD63314F-3FBA-4a1b-812C-EF96358728E7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioClock
        {
            [PreserveSig] int GetFrequency(out ulong pu64Frequency);
            [PreserveSig] int GetPosition(out ulong pu64Position, out ulong pu64QPCPosition);
            [PreserveSig] int GetCharacteristics(out uint pdwCharacteristics);
        }

        [Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioEndpointVolumeCallback
        {
            [PreserveSig] int OnNotify(IntPtr pNotifyData);
        }

        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
            [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
            [PreserveSig] int GetChannelCount(out uint pnChannelCount);
            [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float pfPeak);
        }

        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr SessionControl);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr AudioVolume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        }

        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int SessionCount);
            [PreserveSig] int GetSession(int SessionIndex, out IAudioSessionControl Session);
        }

        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionControl
        {
            [PreserveSig] int GetState(out int pRetVal);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetGroupingParam(out Guid pRetVal);
            [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
        }

        [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int pRetVal);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetGroupingParam(out Guid pRetVal);
            [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetProcessId(out uint pRetVal);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr ppFormat);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr ppFormat);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr MixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, ref PROPVARIANT pv);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bVisible);
        }

        [Guid("568b9108-44bf-40b4-9006-86afe5b5a620"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPolicyConfigVista
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr ppFormat);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr ppFormat);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr MixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, ref PROPERTYKEY key, ref PROPVARIANT pv);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bVisible);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROPERTYKEY
        {
            public Guid fmtid;
            public int pid;
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        public struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public short boolVal;
            [FieldOffset(8)] public uint uintVal;
            [FieldOffset(8)] public IntPtr pwszVal;
        }

        public static AudioFormatInfo ParseWaveFormat(IntPtr pFmt)
        {
            var info = new AudioFormatInfo();
            if (pFmt == IntPtr.Zero) return info;

            ushort tag = (ushort)Marshal.ReadInt16(pFmt, 0);
            info.Channels = (ushort)Marshal.ReadInt16(pFmt, 2);
            info.SampleRate = Marshal.ReadInt32(pFmt, 4);
            info.BlockAlign = (ushort)Marshal.ReadInt16(pFmt, 12);
            info.BitsPerSample = (ushort)Marshal.ReadInt16(pFmt, 14);
            ushort cbSize = (ushort)Marshal.ReadInt16(pFmt, 16);
            info.ValidBitsPerSample = info.BitsPerSample;

            if (tag == 3 && info.BitsPerSample == 32)
            {
                info.Kind = SampleFormatKind.Float32;
            }
            else if (tag == 1)
            {
                if (info.BitsPerSample == 16) info.Kind = SampleFormatKind.Pcm16;
                else if (info.BitsPerSample == 24) info.Kind = SampleFormatKind.Pcm24;
                else if (info.BitsPerSample == 32) info.Kind = SampleFormatKind.Pcm32;
            }
            else if (tag == 0xFFFE && cbSize >= 22)
            {
                info.ValidBitsPerSample = (ushort)Marshal.ReadInt16(pFmt, 18);
                info.ChannelMask = unchecked((uint)Marshal.ReadInt32(pFmt, 20));
                byte[] guidBytes = new byte[16];
                Marshal.Copy(new IntPtr(pFmt.ToInt64() + 24), guidBytes, 0, 16);
                var sub = new Guid(guidBytes);
                if (sub == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT && info.BitsPerSample == 32)
                {
                    info.Kind = SampleFormatKind.Float32;
                }
                else if (sub == KSDATAFORMAT_SUBTYPE_PCM)
                {
                    if (info.BitsPerSample == 16) info.Kind = SampleFormatKind.Pcm16;
                    else if (info.BitsPerSample == 24) info.Kind = SampleFormatKind.Pcm24;
                    else if (info.BitsPerSample == 32 && info.ValidBitsPerSample == 24) info.Kind = SampleFormatKind.Pcm24In32;
                    else if (info.BitsPerSample == 32) info.Kind = SampleFormatKind.Pcm32;
                }
            }
            return info;
        }

        public static IntPtr AllocStandardFloat32Format(int sampleRate, int channels)
        {
            IntPtr p = Marshal.AllocCoTaskMem(18);
            ushort blockAlign = (ushort)(channels * 4);
            Marshal.WriteInt16(p, 0, 3);
            Marshal.WriteInt16(p, 2, (short)channels);
            Marshal.WriteInt32(p, 4, sampleRate);
            Marshal.WriteInt32(p, 8, sampleRate * blockAlign);
            Marshal.WriteInt16(p, 12, (short)blockAlign);
            Marshal.WriteInt16(p, 14, 32);
            Marshal.WriteInt16(p, 16, 0);
            return p;
        }

        public static void SafeReleaseComObject(object obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
            {
                try { Marshal.ReleaseComObject(obj); } catch { }
            }
        }

        public static bool TryOpenAudioRenderClient(
            IMMDevice dev,
            long hnsBufferDuration,
            AudioFormatInfo fallbackFormat,
            bool preferOwnRateChannelsForFallback,
            out IAudioClient audioClient,
            out IAudioRenderClient renderClient,
            out AudioFormatInfo chosenFormat,
            out uint bufferFrames,
            out int lastHResult,
            out string failStage)
        {
            audioClient = null;
            renderClient = null;
            chosenFormat = default(AudioFormatInfo);
            bufferFrames = 0;
            lastHResult = unchecked((int)0x80004005);
            failStage = "InvalidDevice";

            if (dev == null) return false;

            Guid iidAC = IID_IAudioClient;
            object acObj;
            int hrAct = dev.Activate(ref iidAC, CLSCTX_ALL, IntPtr.Zero, out acObj);
            if (hrAct != 0 || acObj == null)
            {
                lastHResult = hrAct != 0 ? hrAct : unchecked((int)0x80004005);
                failStage = "Activate";
                return false;
            }

            var candidateAc = (IAudioClient)acObj;
            IAudioClient initializedAc = null;
            IntPtr pOwnFmt = IntPtr.Zero;
            IntPtr pCleanFmt = IntPtr.Zero;

            try
            {
                int hr = -1;
                AudioFormatInfo ownInfo = default(AudioFormatInfo);

                if (candidateAc.GetMixFormat(out pOwnFmt) == 0 && pOwnFmt != IntPtr.Zero)
                {
                    ownInfo = ParseWaveFormat(pOwnFmt);
                    if (ownInfo.Kind != SampleFormatKind.Unknown && ownInfo.SampleRate > 0 && ownInfo.Channels > 0)
                    {
                        hr = candidateAc.Initialize(0, 0, hnsBufferDuration, 0, pOwnFmt, IntPtr.Zero);
                        if (hr == 0)
                        {
                            initializedAc = candidateAc;
                            candidateAc = null;
                            chosenFormat = ownInfo;
                        }
                    }
                }

                // Always release the first IAudioClient before attempting fallback; WASAPI forbids re-initializing an instance.
                if (candidateAc != null)
                {
                    SafeReleaseComObject(candidateAc);
                    candidateAc = null;
                }

                if (hr != 0)
                {
                    int fbRate;
                    int fbChannels;
                    if (preferOwnRateChannelsForFallback && ownInfo.SampleRate > 0 && (ownInfo.Channels == 1 || ownInfo.Channels == 2))
                    {
                        fbRate = ownInfo.SampleRate;
                        fbChannels = ownInfo.Channels;
                    }
                    else if (fallbackFormat.SampleRate > 0 && fallbackFormat.Channels > 0)
                    {
                        fbRate = fallbackFormat.SampleRate;
                        fbChannels = fallbackFormat.Channels;
                    }
                    else if (ownInfo.SampleRate > 0 && ownInfo.Channels > 0)
                    {
                        fbRate = ownInfo.SampleRate;
                        fbChannels = Math.Min(2, ownInfo.Channels);
                    }
                    else
                    {
                        lastHResult = unchecked((int)0x88890008);
                        failStage = "GetMixFormat";
                        return false;
                    }

                    int hrActFallback = dev.Activate(ref iidAC, CLSCTX_ALL, IntPtr.Zero, out acObj);
                    if (hrActFallback != 0 || acObj == null)
                    {
                        lastHResult = hrActFallback != 0 ? hrActFallback : unchecked((int)0x80004005);
                        failStage = "ActivateFallback";
                        return false;
                    }

                    candidateAc = (IAudioClient)acObj;
                    pCleanFmt = AllocStandardFloat32Format(fbRate, fbChannels);
                    uint autoFlags = AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
                    hr = candidateAc.Initialize(0, autoFlags, hnsBufferDuration, 0, pCleanFmt, IntPtr.Zero);
                    if (hr == 0)
                    {
                        initializedAc = candidateAc;
                        candidateAc = null;
                        chosenFormat = ParseWaveFormat(pCleanFmt);
                    }
                    else
                    {
                        SafeReleaseComObject(candidateAc);
                        candidateAc = null;
                    }
                }

                if (hr != 0 || initializedAc == null)
                {
                    lastHResult = hr;
                    failStage = "Initialize";
                    return false;
                }

                int hrBuf = initializedAc.GetBufferSize(out bufferFrames);
                if (hrBuf != 0 || bufferFrames == 0)
                {
                    lastHResult = hrBuf != 0 ? hrBuf : unchecked((int)0x80004005);
                    failStage = "GetBufferSize";
                    return false;
                }

                object rcObj;
                Guid iidRC = IID_IAudioRenderClient;
                int hrSvc = initializedAc.GetService(ref iidRC, out rcObj);
                if (hrSvc != 0 || rcObj == null)
                {
                    lastHResult = hrSvc != 0 ? hrSvc : unchecked((int)0x80004005);
                    failStage = "GetRenderClient";
                    return false;
                }

                audioClient = initializedAc;
                initializedAc = null;
                renderClient = (IAudioRenderClient)rcObj;
                lastHResult = 0;
                failStage = "";
                return true;
            }
            finally
            {
                if (pOwnFmt != IntPtr.Zero) Marshal.FreeCoTaskMem(pOwnFmt);
                if (pCleanFmt != IntPtr.Zero) Marshal.FreeCoTaskMem(pCleanFmt);
                SafeReleaseComObject(candidateAc);
                SafeReleaseComObject(initializedAc);
            }
        }

        public static void DecodeSamplesToFloat(IntPtr pData, float[] dst, int numFrames, AudioFormatInfo fmt)
        {
            int count = numFrames * fmt.Channels;
            if (count <= 0 || pData == IntPtr.Zero || dst == null || dst.Length < count) return;

            if (fmt.Kind == SampleFormatKind.Float32)
            {
                Marshal.Copy(pData, dst, 0, count);
                return;
            }
            if (fmt.Kind == SampleFormatKind.Pcm16)
            {
                short[] tmp = new short[count];
                Marshal.Copy(pData, tmp, 0, count);
                for (int i = 0; i < count; i++) dst[i] = tmp[i] / 32768f;
                return;
            }
            if (fmt.Kind == SampleFormatKind.Pcm24)
            {
                byte[] raw = new byte[count * 3];
                Marshal.Copy(pData, raw, 0, raw.Length);
                for (int i = 0; i < count; i++)
                {
                    int b0 = raw[i * 3];
                    int b1 = raw[i * 3 + 1];
                    int b2 = (sbyte)raw[i * 3 + 2];
                    int val = (b2 << 16) | (b1 << 8) | b0;
                    dst[i] = val / 8388608f;
                }
                return;
            }
            if (fmt.Kind == SampleFormatKind.Pcm24In32 || fmt.Kind == SampleFormatKind.Pcm32)
            {
                int[] tmp = new int[count];
                Marshal.Copy(pData, tmp, 0, count);
                for (int i = 0; i < count; i++) dst[i] = (float)(tmp[i] / 2147483648.0);
            }
        }

        public static void EncodeFloatToBuffer(float[] src, int framesToWrite, int channels, AudioFormatInfo dstFmt, IntPtr pOut)
        {
            int count = framesToWrite * channels;
            if (count <= 0 || pOut == IntPtr.Zero || src == null) return;

            if (dstFmt.Kind == SampleFormatKind.Float32)
            {
                float[] clean = new float[count];
                int lim = Math.Min(count, src.Length);
                for (int i = 0; i < lim; i++)
                    clean[i] = ChannelMatrix.SanitizeSample(src[i]);
                Marshal.Copy(clean, 0, pOut, count);
                return;
            }
            if (dstFmt.Kind == SampleFormatKind.Pcm16)
            {
                short[] s16 = new short[count];
                int lim = Math.Min(count, src.Length);
                for (int i = 0; i < lim; i++)
                    s16[i] = (short)Math.Round(ChannelMatrix.ClampUnity(src[i]) * 32767f);
                Marshal.Copy(s16, 0, pOut, count);
                return;
            }
            if (dstFmt.Kind == SampleFormatKind.Pcm24)
            {
                byte[] raw = new byte[count * 3];
                int lim = Math.Min(count, src.Length);
                for (int i = 0; i < lim; i++)
                {
                    int iv = (int)Math.Round(ChannelMatrix.ClampUnity(src[i]) * 8388607f);
                    raw[i * 3] = (byte)(iv & 0xFF);
                    raw[i * 3 + 1] = (byte)((iv >> 8) & 0xFF);
                    raw[i * 3 + 2] = (byte)((iv >> 16) & 0xFF);
                }
                Marshal.Copy(raw, 0, pOut, raw.Length);
                return;
            }
            if (dstFmt.Kind == SampleFormatKind.Pcm24In32 || dstFmt.Kind == SampleFormatKind.Pcm32)
            {
                int[] s32 = new int[count];
                int lim = Math.Min(count, src.Length);
                for (int i = 0; i < lim; i++)
                {
                    float v = ChannelMatrix.ClampUnity(src[i]);
                    s32[i] = dstFmt.Kind == SampleFormatKind.Pcm24In32
                        ? ((int)Math.Round(v * 8388607f)) << 8
                        : (int)Math.Round(v * 2147483647.0);
                }
                Marshal.Copy(s32, 0, pOut, count);
            }
        }

        public static string GetDeviceStringProperty(IPropertyStore store, Guid fmtid, int pid, string fallback)
        {
            if (store == null) return fallback;
            var pv = new PROPVARIANT();
            try
            {
                var key = new PROPERTYKEY { fmtid = fmtid, pid = pid };
                if (store.GetValue(ref key, out pv) == 0 && pv.vt == 31 && pv.pwszVal != IntPtr.Zero)
                    return Marshal.PtrToStringUni(pv.pwszVal) ?? fallback;
            }
            catch { }
            finally
            {
                try { PropVariantClear(ref pv); } catch { }
            }
            return fallback;
        }

        public static uint GetDeviceUIntProperty(IPropertyStore store, Guid fmtid, int pid, uint fallback)
        {
            if (store == null) return fallback;
            var pv = new PROPVARIANT();
            try
            {
                var key = new PROPERTYKEY { fmtid = fmtid, pid = pid };
                if (store.GetValue(ref key, out pv) == 0 && pv.vt == 19)
                    return pv.uintVal;
            }
            catch { }
            finally
            {
                try { PropVariantClear(ref pv); } catch { }
            }
            return fallback;
        }

        public static string GetDeviceFriendlyName(IMMDevice dev)
        {
            IPropertyStore store = null;
            try
            {
                if (dev != null && dev.OpenPropertyStore(0, out store) == 0 && store != null)
                    return GetDeviceStringProperty(store, PKEY_GUID_DEVPROP, 14, "Unknown Audio Device");
            }
            catch { }
            finally
            {
                if (store != null) { try { Marshal.ReleaseComObject(store); } catch { } }
            }
            return "Unknown Audio Device";
        }

        public static void ReadEndpointVolumeState(IMMDevice dev, out bool isMuted, out int volPercent)
        {
            isMuted = false;
            volPercent = 100;
            object volObj = null;
            try
            {
                Guid iid = IID_IAudioEndpointVolume;
                if (dev != null && dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out volObj) == 0 && volObj != null)
                {
                    var ev = (IAudioEndpointVolume)volObj;
                    bool m;
                    if (ev.GetMute(out m) == 0) isMuted = m;
                    float s;
                    if (ev.GetMasterVolumeLevelScalar(out s) == 0) volPercent = Math.Max(0, Math.Min(100, (int)Math.Round(s * 100f)));
                }
            }
            catch { }
            finally
            {
                if (volObj != null) { try { Marshal.ReleaseComObject(volObj); } catch { } }
            }
        }

        public static bool SetEndpointVolume(string deviceId, int percent, Guid eventContext)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            object volObj = null;
            try
            {
                en = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (en.GetDevice(deviceId, out dev) != 0 || dev == null) return false;
                Guid iid = IID_IAudioEndpointVolume;
                if (dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out volObj) != 0 || volObj == null) return false;
                float scalar = Math.Max(0f, Math.Min(1f, percent / 100f));
                return ((IAudioEndpointVolume)volObj).SetMasterVolumeLevelScalar(scalar, ref eventContext) == 0;
            }
            catch { return false; }
            finally
            {
                if (volObj != null) { try { Marshal.ReleaseComObject(volObj); } catch { } }
                if (dev != null) { try { Marshal.ReleaseComObject(dev); } catch { } }
                if (en != null) { try { Marshal.ReleaseComObject(en); } catch { } }
            }
        }

        public static bool SetEndpointMute(string deviceId, bool muted, Guid eventContext)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            object volObj = null;
            try
            {
                en = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (en.GetDevice(deviceId, out dev) != 0 || dev == null) return false;
                Guid iid = IID_IAudioEndpointVolume;
                if (dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out volObj) != 0 || volObj == null) return false;
                return ((IAudioEndpointVolume)volObj).SetMute(muted, ref eventContext) == 0;
            }
            catch { return false; }
            finally
            {
                if (volObj != null) { try { Marshal.ReleaseComObject(volObj); } catch { } }
                if (dev != null) { try { Marshal.ReleaseComObject(dev); } catch { } }
                if (en != null) { try { Marshal.ReleaseComObject(en); } catch { } }
            }
        }

        public static bool SetDefaultEndpointForRole(string deviceId, int role)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            object policyObj = null;
            try
            {
                policyObj = new PolicyConfigClient();
                var policy = policyObj as IPolicyConfig;
                if (policy != null && policy.SetDefaultEndpoint(deviceId, role) == 0)
                    return true;
            }
            catch { }
            finally
            {
                if (policyObj != null) { try { Marshal.ReleaseComObject(policyObj); } catch { } }
            }

            object vistaObj = null;
            try
            {
                vistaObj = new PolicyConfigVistaClient();
                var vista = vistaObj as IPolicyConfigVista;
                if (vista != null && vista.SetDefaultEndpoint(deviceId, role) == 0)
                    return true;
            }
            catch { }
            finally
            {
                if (vistaObj != null) { try { Marshal.ReleaseComObject(vistaObj); } catch { } }
            }
            return false;
        }

        public static bool SetDefaultEndpoint(string deviceId, bool includeCommunicationsRole)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            bool ok0 = SetDefaultEndpointForRole(deviceId, 0);
            bool ok1 = SetDefaultEndpointForRole(deviceId, 1);
            if (includeCommunicationsRole) SetDefaultEndpointForRole(deviceId, 2);
            return ok0 || ok1;
        }

        public static string GetWindowsDefaultPlaybackId(IMMDeviceEnumerator enumerator, int role)
        {
            IMMDevice dev = null;
            try
            {
                if (enumerator.GetDefaultAudioEndpoint(0, role, out dev) != 0 || dev == null)
                    return "";
                string id;
                dev.GetId(out id);
                return id ?? "";
            }
            catch { return ""; }
            finally
            {
                if (dev != null) { try { Marshal.ReleaseComObject(dev); } catch { } }
            }
        }

        public static bool HasExternalActiveSession(IMMDevice dev, uint selfPid, out float peak)
        {
            peak = 0f;
            bool hasExternal = false;
            float endpointPeak = 0f;
            object meterObj = null;
            object mgrObj = null;
            IAudioSessionEnumerator se = null;
            try
            {
                Guid iidMeter = IID_IAudioMeterInformation;
                if (dev.Activate(ref iidMeter, CLSCTX_ALL, IntPtr.Zero, out meterObj) == 0 && meterObj != null)
                {
                    float p = 0f;
                    if (((IAudioMeterInformation)meterObj).GetPeakValue(out p) == 0) endpointPeak = p;
                }

                Guid iidMgr = IID_IAudioSessionManager2;
                if (dev.Activate(ref iidMgr, CLSCTX_ALL, IntPtr.Zero, out mgrObj) == 0 && mgrObj != null)
                {
                    if (((IAudioSessionManager2)mgrObj).GetSessionEnumerator(out se) == 0 && se != null)
                    {
                        int count = 0;
                        se.GetCount(out count);
                        float maxExtPeak = 0f;
                        for (int i = 0; i < count; i++)
                        {
                            IAudioSessionControl ctrl = null;
                            try
                            {
                                if (se.GetSession(i, out ctrl) == 0 && ctrl != null)
                                {
                                    int st = 0;
                                    ctrl.GetState(out st);
                                    if (st == 1)
                                    {
                                        var ctrl2 = ctrl as IAudioSessionControl2;
                                        if (ctrl2 != null)
                                        {
                                            uint pid = 0;
                                            ctrl2.GetProcessId(out pid);
                                            if (pid != 0 && pid != selfPid)
                                            {
                                                float sessPeak = 0f;
                                                var sessMeter = ctrl as IAudioMeterInformation;
                                                if (sessMeter != null && sessMeter.GetPeakValue(out sessPeak) == 0)
                                                {
                                                    if (sessPeak > 1e-4f)
                                                    {
                                                        hasExternal = true;
                                                        if (sessPeak > maxExtPeak) maxExtPeak = sessPeak;
                                                    }
                                                }
                                                else if (endpointPeak > 1e-4f)
                                                {
                                                    hasExternal = true;
                                                    if (endpointPeak > maxExtPeak) maxExtPeak = endpointPeak;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            finally
                            {
                                if (ctrl != null) { try { Marshal.ReleaseComObject(ctrl); } catch { } }
                            }
                        }
                        peak = maxExtPeak;
                    }
                }
            }
            catch { }
            finally
            {
                if (se != null) { try { Marshal.ReleaseComObject(se); } catch { } }
                if (mgrObj != null) { try { Marshal.ReleaseComObject(mgrObj); } catch { } }
                if (meterObj != null) { try { Marshal.ReleaseComObject(meterObj); } catch { } }
            }
            return hasExternal;
        }

        // Prevents Windows Stereo Mix Listen feedback screech on Realtek/HDA chips across laptops.
        public static void DisableStereoMixListenSafely()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection col = null;
            object policyObj = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (enumerator.EnumAudioEndpoints(1, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return;
                uint count;
                col.GetCount(out count);

                IPolicyConfig policy = null;
                IPolicyConfigVista vistaPolicy = null;
                try
                {
                    policyObj = new PolicyConfigClient();
                    policy = policyObj as IPolicyConfig;
                }
                catch { }
                if (policy == null)
                {
                    if (policyObj != null) { try { Marshal.ReleaseComObject(policyObj); } catch { } policyObj = null; }
                    try
                    {
                        policyObj = new PolicyConfigVistaClient();
                        vistaPolicy = policyObj as IPolicyConfigVista;
                    }
                    catch { }
                }
                if (policy == null && vistaPolicy == null) return;

                var listenKey = new PROPERTYKEY { fmtid = new Guid("24dbb0fc-9311-4b3d-9cf0-18ff155639d4"), pid = 1 };
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice dev = null;
                    try
                    {
                        if (col.Item(i, out dev) != 0 || dev == null) continue;
                        string name = GetDeviceFriendlyName(dev);
                        if (name.IndexOf("Stereo Mix", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string id;
                            if (dev.GetId(out id) != 0 || string.IsNullOrEmpty(id)) continue;
                            var cur = new PROPVARIANT();
                            int hrGet = policy != null
                                ? policy.GetPropertyValue(id, 0, ref listenKey, out cur)
                                : vistaPolicy.GetPropertyValue(id, 0, ref listenKey, out cur);
                            if (hrGet == 0)
                            {
                                bool wasListening = cur.vt == 11 && cur.boolVal != 0;
                                PropVariantClear(ref cur);
                                if (wasListening)
                                {
                                    var off = new PROPVARIANT { vt = 11, boolVal = 0 };
                                    if (policy != null) policy.SetPropertyValue(id, 0, ref listenKey, ref off);
                                    else vistaPolicy.SetPropertyValue(id, 0, ref listenKey, ref off);
                                    AppLog.Write("Disabled Stereo Mix Listen feedback loop on [" + name + "]");
                                }
                            }
                        }
                    }
                    finally
                    {
                        if (dev != null) { try { Marshal.ReleaseComObject(dev); } catch { } }
                    }
                }
            }
            catch { }
            finally
            {
                if (policyObj != null) { try { Marshal.ReleaseComObject(policyObj); } catch { } }
                if (col != null) { try { Marshal.ReleaseComObject(col); } catch { } }
                if (enumerator != null) { try { Marshal.ReleaseComObject(enumerator); } catch { } }
            }
        }
    }
}
