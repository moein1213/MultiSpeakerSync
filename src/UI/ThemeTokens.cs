using System;
using System.Drawing;

namespace MultiSpeakerSync.UI
{
    public static class ThemeTokens
    {
        public static readonly Color CanvasBg = Color.FromArgb(248, 250, 252);       // #F8FAFC
        public static readonly Color SurfaceBg = Color.FromArgb(255, 255, 255);      // #FFFFFF
        public static readonly Color SurfaceMutedBg = Color.FromArgb(241, 245, 249); // #F1F5F9
        public static readonly Color SurfaceAnchorBg = Color.FromArgb(240, 253, 250);// #F0FDFA

        // >= 3.7:1 against white/light surfaces (WCAG 1.4.11 non-text contrast compliance)
        public static readonly Color BorderSubtle = Color.FromArgb(100, 116, 139);   // #64748B
        public static readonly Color BorderFocus = Color.FromArgb(15, 118, 110);     // #0F766E

        public static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);       // #0F172A (~18:1 on white)
        public static readonly Color TextSecondary = Color.FromArgb(51, 65, 85);     // #334155 (~9.9:1 on white)
        public static readonly Color TextMuted = Color.FromArgb(71, 85, 105);        // #475569 (~7.5:1 on white)

        public static readonly Color AccentBg = Color.FromArgb(15, 118, 110);        // #0F766E (~5.5:1 w/ white)
        public static readonly Color AccentText = Color.FromArgb(17, 94, 89);        // #115E59 (~7.6:1 on light teal)
        public static readonly Color AccentSoftBg = Color.FromArgb(204, 251, 241);   // #CCFBF1

        public static readonly Color SuccessBg = Color.FromArgb(220, 252, 231);      // #DCFCE7
        public static readonly Color SuccessFg = Color.FromArgb(20, 83, 45);         // #14532D (~9.2:1)
        public static readonly Color SuccessSolidBg = Color.FromArgb(21, 128, 61);   // #15803D (~5.0:1 w/ white)

        public static readonly Color WarningBg = Color.FromArgb(254, 243, 199);      // #FEF3C7
        public static readonly Color WarningFg = Color.FromArgb(120, 53, 15);        // #78350F (~7.6:1)

        public static readonly Color DangerBg = Color.FromArgb(254, 226, 226);       // #FEE2E2
        public static readonly Color DangerFg = Color.FromArgb(153, 27, 27);         // #991B1B (~7.2:1)

        public static readonly Color NeutralBtnBg = Color.FromArgb(226, 232, 240);   // #E2E8F0
        public static readonly Color NeutralBtnFg = Color.FromArgb(15, 23, 42);      // #0F172A

        public static string IsolateLtr(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return "\u200E" + text + "\u200E";
        }

        public static double ComputeContrastRatio(Color fg, Color bg)
        {
            double l1 = RelativeLuminance(fg);
            double l2 = RelativeLuminance(bg);
            double hi = Math.Max(l1, l2);
            double lo = Math.Min(l1, l2);
            return (hi + 0.05) / (lo + 0.05);
        }

        private static double RelativeLuminance(Color c)
        {
            double r = Linearize(c.R / 255.0);
            double g = Linearize(c.G / 255.0);
            double b = Linearize(c.B / 255.0);
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        private static double Linearize(double channel)
        {
            return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
    }
}
