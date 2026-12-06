using System;
using System.Runtime.InteropServices;
using MultiSpeakerSync.Domain;

namespace MultiSpeakerSync.Infrastructure
{
    public struct EndpointMetadata
    {
        public string FriendlyName;
        public string EnumeratorName;
        public string DeviceInstanceId;
        public uint FormFactor;
        public DeviceKind Kind;
        public bool IsFilteredHandsFree;
        public bool IsBluetooth;
        public bool IsHdmi;
        public bool IsVirtual;
    }

    public static class DeviceClassifier
    {
        public static EndpointMetadata InspectDevice(CoreAudioInterop.IMMDevice dev)
        {
            string name = "Unknown Audio Device";
            string enumName = "";
            string devId = "";
            uint formFactor = 10;

            CoreAudioInterop.IPropertyStore store = null;
            try
            {
                if (dev != null && dev.OpenPropertyStore(0, out store) == 0 && store != null)
                {
                    name = CoreAudioInterop.GetDeviceStringProperty(store, CoreAudioInterop.PKEY_GUID_DEVPROP, 14, name);
                    enumName = CoreAudioInterop.GetDeviceStringProperty(store, CoreAudioInterop.PKEY_GUID_DEVPROP, 24, "");
                    devId = CoreAudioInterop.GetDeviceStringProperty(store, CoreAudioInterop.PKEY_GUID_ENDPOINT_DEVID, 2, "");
                    formFactor = CoreAudioInterop.GetDeviceUIntProperty(store, CoreAudioInterop.PKEY_GUID_FORMFACTOR, 0, 10);
                }
            }
            catch { }
            finally
            {
                if (store != null) { try { Marshal.ReleaseComObject(store); } catch { } }
            }

            return ClassifyFromProperties(name, enumName, devId, formFactor);
        }

        // Pure property classification exposed separately for automated unit verification without COM mocks.
        public static EndpointMetadata ClassifyFromProperties(string name, string enumName, string devInstanceId, uint formFactor)
        {
            string safeName = name ?? "";
            string safeEnum = enumName ?? "";
            string safeDevId = devInstanceId ?? "";
            string lowerName = safeName.ToLowerInvariant();
            string upperDev = safeDevId.ToUpperInvariant();
            string upperEnum = safeEnum.ToUpperInvariant();

            bool isBtTransport =
                upperEnum.StartsWith("BTH", StringComparison.Ordinal) ||
                upperDev.Contains("BTHNUM") ||
                upperDev.Contains("BTHLE") ||
                upperDev.Contains("BTHENUM") ||
                upperDev.Contains("LINKTYPE_03") ||
                upperDev.Contains("0000110B") ||
                upperDev.Contains("0000111E") ||
                lowerName.Contains("bluetooth") ||
                lowerName.Contains("a2dp");

            bool isHandsFree =
                string.Equals(upperEnum, "BTHHFENUM", StringComparison.Ordinal) ||
                upperDev.Contains("BTHHFPAUDIO") ||
                upperDev.Contains("0000111E") ||
                lowerName.Contains("hands-free") ||
                lowerName.Contains("ag audio") ||
                (formFactor == 5 && isBtTransport);

            bool isVirtual =
                lowerName.Contains("vb-audio") ||
                lowerName.Contains("cable input") ||
                lowerName.Contains("voicemeeter") ||
                lowerName.Contains("virtual audio");

            bool isHdmi =
                formFactor == 9 ||
                lowerName.Contains("hdmi") ||
                lowerName.Contains("displayport") ||
                lowerName.Contains("nvidia output") ||
                lowerName.Contains("amd high definition");

            bool isUsb = !isBtTransport && !isVirtual && (string.Equals(upperEnum, "USB", StringComparison.Ordinal) || upperDev.Contains("USB\\"));

            DeviceKind kind;
            if (isVirtual) kind = DeviceKind.VirtualBus;
            else if (isBtTransport) kind = DeviceKind.Bluetooth;
            else if (isHdmi) kind = DeviceKind.HdmiDisplay;
            else if (isUsb) kind = DeviceKind.UsbAudio;
            else if (formFactor == 3 || formFactor == 5) kind = DeviceKind.WiredHeadphones;
            else if (formFactor == 1) kind = DeviceKind.InternalSpeaker;
            else kind = DeviceKind.Other;

            return new EndpointMetadata
            {
                FriendlyName = safeName,
                EnumeratorName = safeEnum,
                DeviceInstanceId = safeDevId,
                FormFactor = formFactor,
                Kind = kind,
                IsFilteredHandsFree = isHandsFree,
                IsBluetooth = isBtTransport,
                IsHdmi = isHdmi,
                IsVirtual = isVirtual
            };
        }
    }
}
