using System;
using System.Globalization;

namespace MultiSpeakerSync.Domain
{
    public static class PersianErrors
    {
        public static ErrorInfo FromHResult(int hresult, string contextLabel, string deviceName)
        {
            string hex = "0x" + hresult.ToString("X8", CultureInfo.InvariantCulture);
            string trace = Guid.NewGuid().ToString("N").Substring(0, 8);
            string devFallback = AppLocalization.T("eng_default_device");
            string dev = string.IsNullOrEmpty(deviceName) ? devFallback : ("\u200E" + deviceName + "\u200E");

            var info = new ErrorInfo
            {
                HResultHex = hex,
                TraceId = trace,
                TechnicalDetail = (contextLabel ?? "") + " | Device=" + (deviceName ?? "") + " | HR=" + hex
            };

            uint hr = unchecked((uint)hresult);
            if (hr == 0x88890004 || hr == 0x88890017)
            {
                info.Code = "DEVICE_DISCONNECTED";
                info.TitleFa = AppLocalization.T("err_disc_title");
                info.MessageFa = AppLocalization.F("err_disc_msg_fmt", dev);
                info.ActionFa = AppLocalization.T("err_disc_act");
                return info;
            }
            if (hr == 0x8889000A || hr == 0x8889000E)
            {
                info.Code = "DEVICE_EXCLUSIVE_IN_USE";
                info.TitleFa = AppLocalization.T("err_excl_title");
                info.MessageFa = AppLocalization.F("err_excl_msg_fmt", dev);
                info.ActionFa = AppLocalization.T("err_excl_act");
                return info;
            }
            if (hr == 0x88890008 || hr == 0x88890019)
            {
                info.Code = "UNSUPPORTED_FORMAT";
                info.TitleFa = AppLocalization.T("err_fmt_title");
                info.MessageFa = AppLocalization.F("err_fmt_msg_fmt", dev);
                info.ActionFa = AppLocalization.T("err_fmt_act");
                return info;
            }
            if (hr == 0x88890001 || hr == 0x88890002 || hr == 0x88890006 || hr == 0x8889000F || hr == 0x88890016)
            {
                info.Code = "BUFFER_OR_INIT_ERROR";
                info.TitleFa = AppLocalization.T("err_buf_title");
                info.MessageFa = AppLocalization.F("err_buf_msg_fmt", dev);
                info.ActionFa = AppLocalization.T("err_buf_act");
                return info;
            }
            if (hr == 0x88890010 || hr == 0x80070426)
            {
                info.Code = "WINDOWS_AUDIO_SERVICE_STOPPED";
                info.TitleFa = AppLocalization.T("err_svc_title");
                info.MessageFa = AppLocalization.T("err_svc_msg");
                info.ActionFa = AppLocalization.T("err_svc_act");
                return info;
            }
            if (hr == 0x80070005)
            {
                info.Code = "ACCESS_DENIED";
                info.TitleFa = AppLocalization.T("err_perm_title");
                info.MessageFa = AppLocalization.F("err_perm_msg_fmt", dev);
                info.ActionFa = AppLocalization.T("err_perm_act");
                return info;
            }
            if (hr == 0x80070490 || hr == 0x80040154)
            {
                info.Code = "AUDIO_SERVICE_OR_NOT_FOUND";
                info.TitleFa = AppLocalization.T("err_notfound_title");
                info.MessageFa = AppLocalization.F("err_notfound_msg_fmt", dev);
                info.ActionFa = AppLocalization.T("err_notfound_act");
                return info;
            }

            info.Code = "AUDIO_DRIVER_ERROR";
            info.TitleFa = AppLocalization.T("err_unk_title");
            info.MessageFa = AppLocalization.F("err_unk_msg_fmt", dev, "\u200E" + hex + "\u200E");
            info.ActionFa = AppLocalization.T("err_unk_act");
            return info;
        }

        public static ErrorInfo FromException(Exception ex, string contextLabel)
        {
            int hr = ex != null ? System.Runtime.InteropServices.Marshal.GetHRForException(ex) : unchecked((int)0x80004005);
            ErrorInfo info = FromHResult(hr, contextLabel, "");
            if (ex != null)
                info.TechnicalDetail = (contextLabel ?? "") + " | " + ex.GetType().Name + ": " + ex.Message + " | HR=" + info.HResultHex;
            return info;
        }
    }
}
