using System;

namespace MultiSpeakerSync.Domain
{
    // Closed-loop PI controller regulating WASAPI render buffer padding and handling adaptive underrun protection.
    public sealed class BufferSyncController
    {
        private readonly bool _isBluetooth;
        private readonly int _sampleRate;
        private readonly int _bufferFrames;
        private int _targetPaddingMs;
        private int _observedPacketMs;
        private double _integralError;
        private int _underrunCount;
        private long _lastUnderrunTicks;
        private long _lastStepTicks;
        private bool _wasActiveRender;

        public int TargetPaddingMs { get { return _targetPaddingMs; } }
        public int TargetPaddingFrames { get { return Math.Min(_bufferFrames - 32, (_sampleRate * _targetPaddingMs) / 1000); } }
        public int UnderrunCount { get { return _underrunCount; } }
        public double CurrentRateAdjustment { get; private set; }

        public BufferSyncController(bool isBluetooth, int sampleRate, int bufferFrames)
        {
            _isBluetooth = isBluetooth;
            _sampleRate = Math.Max(8000, sampleRate);
            _bufferFrames = Math.Max(256, bufferFrames);
            _targetPaddingMs = isBluetooth ? 55 : 15;
            _observedPacketMs = 10;
            int maxSafeMs = Math.Max(12, (int)((_bufferFrames * 1000L) / _sampleRate) - 18);
            if (_targetPaddingMs > maxSafeMs) _targetPaddingMs = maxSafeMs;
            CurrentRateAdjustment = 1.0;
        }

        public void ResetStream()
        {
            _integralError = 0.0;
            CurrentRateAdjustment = 1.0;
            _wasActiveRender = false;
            _lastStepTicks = 0;
        }

        // Automatically ensures target padding stays safely above capture packet cadence (e.g., 20-40ms BT loopback bursts).
        public void AdaptToPacketMs(int packetMs)
        {
            if (packetMs <= 0 || packetMs > 80) return;
            if (packetMs > _observedPacketMs)
            {
                _observedPacketMs = packetMs;
                int minNeeded = _isBluetooth ? Math.Max(55, packetMs + 14) : Math.Max(15, packetMs + 6);
                int maxBufMs = Math.Max(15, (int)((_bufferFrames * 1000L) / _sampleRate) - 20);
                int clamped = Math.Min(maxBufMs, minNeeded);
                if (clamped > _targetPaddingMs)
                    _targetPaddingMs = clamped;
            }
        }

        public double Step(uint currentPaddingFrames, bool isStarted, bool hasSignal, long nowTicksMs)
        {
            return Step(currentPaddingFrames, isStarted, hasSignal, 0, nowTicksMs);
        }

        // Returns the multiplicative sample-rate adjustment (~0.992..1.008) to hold padding steady at TargetPaddingFrames.
        public double Step(uint currentPaddingFrames, bool isStarted, bool hasSignal, int queuedOverflowFrames, long nowTicksMs)
        {
            if (!isStarted)
            {
                CurrentRateAdjustment = 1.0;
                return 1.0;
            }

            if (_wasActiveRender && hasSignal && currentPaddingFrames == 0 && queuedOverflowFrames == 0)
            {
                _underrunCount++;
                if (nowTicksMs - _lastUnderrunTicks >= 1800)
                {
                    _lastUnderrunTicks = nowTicksMs;
                    int capMs = _isBluetooth ? 95 : 70;
                    int maxBufMs = Math.Max(20, (int)((_bufferFrames * 1000L) / _sampleRate) - 18);
                    int limit = Math.Min(capMs, maxBufMs);
                    if (_targetPaddingMs < limit)
                        _targetPaddingMs = Math.Min(limit, _targetPaddingMs + 10);
                }
            }
            _wasActiveRender = hasSignal;

            double dtWeight = 1.0;
            if (_lastStepTicks > 0 && nowTicksMs >= _lastStepTicks)
            {
                long dt = nowTicksMs - _lastStepTicks;
                if (dt == 0) dtWeight = 0.25; // burst-packet inside same tick: dampen integration
                else dtWeight = Clamp(dt / 10.0, 0.25, 2.5);
            }
            _lastStepTicks = nowTicksMs;

            double effectivePadding = currentPaddingFrames + queuedOverflowFrames;
            double targetFrames = TargetPaddingFrames;
            double errorFrames = targetFrames - effectivePadding;

            // Deadband of +/- 1.5 ms to avoid needless pitch micro-slewing when steady while preserving integral drift lock.
            double deadband = _sampleRate * 0.0015;
            if (Math.Abs(errorFrames) < deadband)
            {
                _integralError *= 0.995;
                CurrentRateAdjustment = 1.0 + Clamp(_integralError * 0.000008, -0.008, 0.008);
                return CurrentRateAdjustment;
            }

            // Positive error = padding is too low -> speed up slightly (>1.0) to produce more frames; negative = slow down (<1.0).
            double errorMs = (errorFrames * 1000.0) / _sampleRate;
            _integralError = Clamp(_integralError + (errorMs * dtWeight), -600.0, 600.0);

            double pTerm = errorMs * 0.00016;
            double iTerm = _integralError * 0.000008;
            double delta = Clamp(pTerm + iTerm, -0.008, 0.008);
            CurrentRateAdjustment = 1.0 + delta;
            return CurrentRateAdjustment;
        }

        // Returns true only when total render + queued backlog exceeds healthy burst ceiling.
        public bool ShouldTrimExcessInput(uint totalBacklogFrames)
        {
            int packetMargin = (_sampleRate * Math.Max(20, _observedPacketMs * 2)) / 1000;
            int minMargin = (_sampleRate * 55) / 1000;
            int burstThreshold = TargetPaddingFrames + Math.Max(minMargin, packetMargin);
            return totalBacklogFrames > burstThreshold;
        }

        private static double Clamp(double val, double min, double max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }
    }
}
