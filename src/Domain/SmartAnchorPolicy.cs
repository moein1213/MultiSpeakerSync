using System;
using System.Collections.Generic;

namespace MultiSpeakerSync.Domain
{
    public sealed class AnchorElectionResult
    {
        public string AnchorId { get; set; }
        public bool IsAutomatic { get; set; }
        public string Reason { get; set; }
    }

    public static class SmartAnchorPolicy
    {
        // Elects which enabled output acts as Windows Default (Anchor).
        // Priority when automatic: VirtualBus -> Bluetooth -> CurrentWindowsDefault -> FirstEnabled.
        public static AnchorElectionResult Elect(
            IList<AudioDeviceInfo> devices,
            string preferredAnchorId,
            string currentWindowsDefaultId)
        {
            var result = new AnchorElectionResult { AnchorId = "", IsAutomatic = true, Reason = "none" };
            if (devices == null || devices.Count == 0) return result;

            var enabled = new List<AudioDeviceInfo>();
            for (int i = 0; i < devices.Count; i++)
            {
                if (devices[i].Enabled) enabled.Add(devices[i]);
            }

            if (enabled.Count == 0)
            {
                AudioDeviceInfo defMatch = FindById(devices, currentWindowsDefaultId);
                result.AnchorId = defMatch != null ? defMatch.Id : devices[0].Id;
                result.Reason = "no-enabled-fallback";
                return result;
            }

            // Virtual bus overrides hardware because it allows independent delay on every physical speaker.
            for (int i = 0; i < enabled.Count; i++)
            {
                if (enabled[i].IsVirtual)
                {
                    result.AnchorId = enabled[i].Id;
                    result.IsAutomatic = true;
                    result.Reason = "virtual-bus";
                    return result;
                }
            }

            if (!string.IsNullOrEmpty(preferredAnchorId))
            {
                AudioDeviceInfo preferred = FindById(enabled, preferredAnchorId);
                if (preferred != null)
                {
                    result.AnchorId = preferred.Id;
                    result.IsAutomatic = false;
                    result.Reason = "user-preferred";
                    return result;
                }
            }

            // Prefer current Windows Default if it is already Bluetooth (keeps stable user BT choice across two BT headphones).
            AudioDeviceInfo curDefEnabled = FindById(enabled, currentWindowsDefaultId);
            if (curDefEnabled != null && curDefEnabled.IsBluetooth)
            {
                result.AnchorId = curDefEnabled.Id;
                result.Reason = "active-bt-default";
                return result;
            }

            // Otherwise pick the first enabled Bluetooth endpoint so fast wired/laptop speakers can be delayed to match BT lag.
            for (int i = 0; i < enabled.Count; i++)
            {
                if (enabled[i].IsBluetooth)
                {
                    result.AnchorId = enabled[i].Id;
                    result.Reason = "auto-bluetooth";
                    return result;
                }
            }

            if (curDefEnabled != null)
            {
                result.AnchorId = curDefEnabled.Id;
                result.Reason = "current-default";
                return result;
            }

            result.AnchorId = enabled[0].Id;
            result.Reason = "first-enabled";
            return result;
        }

        public static int ResolveEffectiveDelayMs(AudioDeviceInfo anchor, AudioDeviceInfo target, AppSettings settings)
        {
            if (target == null || anchor == null) return 0;
            if (string.Equals(anchor.Id, target.Id, StringComparison.OrdinalIgnoreCase)) return 0;

            if (settings != null && settings.PairDelaysMs != null)
            {
                string key = AppSettings.BuildPairKey(anchor.Id, target.Id);
                int stored;
                if (settings.PairDelaysMs.TryGetValue(key, out stored))
                    return AppSettings.ClampDelay(stored);
            }

            if ((anchor.IsBluetooth || anchor.IsVirtual) && !target.IsBluetooth)
                return AppSettings.DefaultBluetoothSyncDelayMs;

            return 0;
        }

        public static string BuildBluetoothSyncWarning(
            bool mirrorEnabled,
            bool hasEnabledBluetooth,
            AudioDeviceInfo anchorObj,
            AudioDeviceInfo captureObj)
        {
            if (!mirrorEnabled || !hasEnabledBluetooth) return "";

            if (anchorObj != null && !anchorObj.IsBluetooth && !anchorObj.IsVirtual)
            {
                return AppLocalization.T("warn_anchor_wired");
            }

            if (captureObj != null && !captureObj.IsBluetooth && !captureObj.IsVirtual)
            {
                string capLabel = string.IsNullOrEmpty(captureObj.Name)
                    ? AppLocalization.T("warn_non_bt_cap_fallback")
                    : ("\u200E" + captureObj.Name + "\u200E");
                return AppLocalization.F("warn_capture_non_bt_fmt", capLabel);
            }

            return "";
        }

        private static AudioDeviceInfo FindById(IList<AudioDeviceInfo> list, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return list[i];
            }
            return null;
        }
    }
}
