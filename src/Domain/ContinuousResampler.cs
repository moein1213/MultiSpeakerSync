using System;

namespace MultiSpeakerSync.Domain
{
    // Phase-continuous linear sample rate converter preserving the boundary frame and fractional phase across packets.
    public sealed class ContinuousResampler
    {
        private readonly int _channels;
        private readonly float[] _prevFrame;
        private bool _hasPrev;
        private double _phase;

        public ContinuousResampler(int channels)
        {
            if (channels <= 0) throw new ArgumentOutOfRangeException("channels");
            _channels = channels;
            _prevFrame = new float[channels];
            _hasPrev = false;
            _phase = 0.0;
        }

        public void Reset()
        {
            Array.Clear(_prevFrame, 0, _prevFrame.Length);
            _hasPrev = false;
            _phase = 0.0;
        }

        // rateRatio = dstRate / srcRate * clockDriftMultiplier.
        // Returns number of output frames written into dst.
        public int Process(float[] src, int srcFrames, double rateRatio, float[] dst)
        {
            if (src == null || dst == null || srcFrames <= 0 || rateRatio <= 0.0) return 0;

            if (!_hasPrev)
            {
                for (int c = 0; c < _channels; c++) _prevFrame[c] = src[c];
                _hasPrev = true;
                _phase = 0.0;
            }

            double step = 1.0 / rateRatio;
            int maxDstFrames = dst.Length / _channels;
            int outFrames = 0;

            // Stop before srcFrames - 1 so i1 stays inside the current packet; _prevFrame bridges into the next packet.
            while (_phase < (srcFrames - 1) && outFrames < maxDstFrames)
            {
                int dstBase = outFrames * _channels;
                if (_phase < 0.0)
                {
                    float frac = (float)(_phase + 1.0);
                    for (int c = 0; c < _channels; c++)
                    {
                        float s0 = _prevFrame[c];
                        float s1 = src[c];
                        dst[dstBase + c] = s0 + (s1 - s0) * frac;
                    }
                }
                else
                {
                    int i0 = (int)_phase;
                    int i1 = i0 + 1;
                    float frac = (float)(_phase - i0);
                    int b0 = i0 * _channels;
                    int b1 = i1 * _channels;
                    for (int c = 0; c < _channels; c++)
                    {
                        float s0 = src[b0 + c];
                        float s1 = src[b1 + c];
                        dst[dstBase + c] = s0 + (s1 - s0) * frac;
                    }
                }
                outFrames++;
                _phase += step;
            }

            int lastBase = (srcFrames - 1) * _channels;
            for (int c = 0; c < _channels; c++)
                _prevFrame[c] = src[lastBase + c];

            _phase -= srcFrames;
            return outFrames;
        }
    }
}
