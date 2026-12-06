using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MultiSpeakerSync.Infrastructure
{
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class DeviceNotificationClient : CoreAudioInterop.IMMNotificationClient
    {
        private readonly Action _onChanged;

        public DeviceNotificationClient(Action onChanged)
        {
            _onChanged = onChanged;
        }

        public void OnDeviceStateChanged(string pwstrDeviceId, int dwNewState)
        {
            AppLog.Write("MMNotification: StateChanged id=" + pwstrDeviceId + " state=" + dwNewState);
            Raise();
        }

        public void OnDeviceAdded(string pwstrDeviceId)
        {
            AppLog.Write("MMNotification: DeviceAdded id=" + pwstrDeviceId);
            Raise();
        }

        public void OnDeviceRemoved(string pwstrDeviceId)
        {
            AppLog.Write("MMNotification: DeviceRemoved id=" + pwstrDeviceId);
            Raise();
        }

        public void OnDefaultDeviceChanged(int flow, int role, string pwstrDefaultDeviceId)
        {
            if (flow == 0 && (role == 0 || role == 1))
            {
                AppLog.Write("MMNotification: DefaultChanged role=" + role + " id=" + pwstrDefaultDeviceId);
                Raise();
            }
        }

        public void OnPropertyValueChanged(string pwstrDeviceId, CoreAudioInterop.PROPERTYKEY key)
        {
            // Ignore noisy property churn; friendly name changes are rare and handled on state/reconcile.
        }

        private void Raise()
        {
            Action cb = _onChanged;
            if (cb != null) cb();
        }
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class EndpointVolumeWatcher : CoreAudioInterop.IAudioEndpointVolumeCallback, IDisposable
    {
        private readonly string _deviceId;
        private readonly Guid _ignoreContext;
        private readonly Action<string, bool, int> _onVolumeChanged;
        private CoreAudioInterop.IAudioEndpointVolume _endpointVolume;
        private bool _registered;

        public string DeviceId { get { return _deviceId; } }

        public EndpointVolumeWatcher(
            CoreAudioInterop.IMMDevice dev,
            string deviceId,
            Guid ignoreContext,
            Action<string, bool, int> onVolumeChanged)
        {
            _deviceId = deviceId;
            _ignoreContext = ignoreContext;
            _onVolumeChanged = onVolumeChanged;
            try
            {
                object volObj;
                Guid iid = CoreAudioInterop.IID_IAudioEndpointVolume;
                if (dev != null && dev.Activate(ref iid, CoreAudioInterop.CLSCTX_ALL, IntPtr.Zero, out volObj) == 0 && volObj != null)
                {
                    _endpointVolume = (CoreAudioInterop.IAudioEndpointVolume)volObj;
                    if (_endpointVolume.RegisterControlChangeNotify(this) == 0)
                        _registered = true;
                }
            }
            catch { }
        }

        public int OnNotify(IntPtr pNotifyData)
        {
            if (pNotifyData == IntPtr.Zero) return 0;
            try
            {
                byte[] guidBytes = new byte[16];
                Marshal.Copy(pNotifyData, guidBytes, 0, 16);
                var ctx = new Guid(guidBytes);
                if (ctx == _ignoreContext) return 0;

                int mutedInt = Marshal.ReadInt32(pNotifyData, 16);
                int volRaw = Marshal.ReadInt32(pNotifyData, 20);
                float scalar = BitConverter.ToSingle(BitConverter.GetBytes(volRaw), 0);
                int pct = Math.Max(0, Math.Min(100, (int)Math.Round(scalar * 100f)));

                Action<string, bool, int> cb = _onVolumeChanged;
                if (cb != null) cb(_deviceId, mutedInt != 0, pct);
            }
            catch { }
            return 0;
        }

        public void Dispose()
        {
            if (_endpointVolume != null)
            {
                if (_registered)
                {
                    try { _endpointVolume.UnregisterControlChangeNotify(this); } catch { }
                    _registered = false;
                }
                try { Marshal.ReleaseComObject(_endpointVolume); } catch { }
                _endpointVolume = null;
            }
        }
    }
}
