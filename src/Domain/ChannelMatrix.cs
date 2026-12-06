using System;

namespace MultiSpeakerSync.Domain
{
    public static class ChannelMatrix
    {
        public static float SanitizeSample(float s)
        {
            if (float.IsNaN(s) || float.IsInfinity(s)) return 0f;
            return s;
        }

        public static float ClampUnity(float s)
        {
            if (!(s >= -1.0f && s <= 1.0f))
            {
                if (float.IsNaN(s)) return 0f;
                return s > 1.0f ? 1.0f : -1.0f;
            }
            return s;
        }

        // ITU-R BS.775 downmix / clean upmix without overwriting channels or dropping surround center/rear energy.
        public static void Convert(float[] src, int srcFrames, int srcCh, float[] dst, int dstCh)
        {
            if (src == null || dst == null || srcFrames <= 0 || srcCh <= 0 || dstCh <= 0) return;

            int maxSrcFrames = Math.Min(srcFrames, src.Length / srcCh);
            int maxDstFrames = Math.Min(maxSrcFrames, dst.Length / dstCh);

            if (srcCh == dstCh)
            {
                int total = maxDstFrames * srcCh;
                for (int i = 0; i < total; i++)
                    dst[i] = SanitizeSample(src[i]);
                return;
            }

            if (srcCh == 1 && dstCh >= 2)
            {
                for (int f = 0; f < maxDstFrames; f++)
                {
                    float mono = SanitizeSample(src[f]);
                    int b = f * dstCh;
                    dst[b] = mono;
                    dst[b + 1] = mono;
                    for (int c = 2; c < dstCh; c++) dst[b + c] = 0f;
                }
                return;
            }

            if (dstCh == 1)
            {
                DownmixToMono(src, maxDstFrames, srcCh, dst);
                return;
            }

            if (dstCh == 2 && srcCh >= 3)
            {
                DownmixToStereo(src, maxDstFrames, srcCh, dst);
                return;
            }

            // General fallback / upmix (e.g. stereo -> 5.1/7.1): preserve FL/FR cleanly, zero unmapped surrounds.
            for (int f = 0; f < maxDstFrames; f++)
            {
                int sBase = f * srcCh;
                int dBase = f * dstCh;
                for (int c = 0; c < dstCh; c++)
                {
                    dst[dBase + c] = c < srcCh ? SanitizeSample(src[sBase + c]) : 0f;
                }
            }
        }

        private static void DownmixToMono(float[] src, int frames, int srcCh, float[] dst)
        {
            for (int f = 0; f < frames; f++)
            {
                int b = f * srcCh;
                float fl = SanitizeSample(src[b]);
                float fr = srcCh >= 2 ? SanitizeSample(src[b + 1]) : fl;
                float sum = 0.5f * (fl + fr);
                if (srcCh == 4)
                {
                    // Quad: FL(0), FR(1), RL(2), RR(3)
                    sum += 0.25f * (SanitizeSample(src[b + 2]) + SanitizeSample(src[b + 3]));
                }
                else
                {
                    if (srcCh >= 3) sum += 0.3535f * SanitizeSample(src[b + 2]);
                    if (srcCh >= 6)
                        sum += 0.25f * (SanitizeSample(src[b + 4]) + SanitizeSample(src[b + 5]));
                    if (srcCh >= 8)
                        sum += 0.25f * (SanitizeSample(src[b + 6]) + SanitizeSample(src[b + 7]));
                }
                dst[f] = ClampUnity(sum);
            }
        }

        private static void DownmixToStereo(float[] src, int frames, int srcCh, float[] dst)
        {
            for (int f = 0; f < frames; f++)
            {
                int b = f * srcCh;
                float fl = SanitizeSample(src[b]);
                float fr = SanitizeSample(src[b + 1]);
                float fc = srcCh >= 3 ? SanitizeSample(src[b + 2]) : 0f;

                float l = 0.7071f * fl + 0.5000f * fc;
                float r = 0.7071f * fr + 0.5000f * fc;

                if (srcCh == 4)
                {
                    // Quad: FL, FR, RL, RR
                    l += 0.5000f * SanitizeSample(src[b + 2]);
                    r += 0.5000f * SanitizeSample(src[b + 3]);
                    // Undo extra center addition on index 2 for 4ch quad
                    l -= 0.5000f * fc;
                    r -= 0.5000f * fc;
                }
                else if (srcCh >= 6)
                {
                    // 5.1 / 7.1 standard layout: FL(0), FR(1), FC(2), LFE(3), BL(4), BR(5), SL(6), SR(7)
                    l += 0.5000f * SanitizeSample(src[b + 4]);
                    r += 0.5000f * SanitizeSample(src[b + 5]);
                    if (srcCh >= 8)
                    {
                        l += 0.5000f * SanitizeSample(src[b + 6]);
                        r += 0.5000f * SanitizeSample(src[b + 7]);
                    }
                }

                int d = f * 2;
                dst[d] = ClampUnity(l);
                dst[d + 1] = ClampUnity(r);
            }
        }
    }
}
