using System;

namespace MultiSpeakerSync.Domain
{
    // Zero-allocation circular audio delay line with click-free crossfade when delay changes at runtime.
    public sealed class DelayRingBuffer
    {
        private readonly float[] _ring;
        private readonly int _capacityFrames;
        private readonly int _channels;
        private int _writeFrame;
        private int _currentDelayFrames;
        private int _pendingDelayFrames;
        private int _queuedDelayFrames;
        private bool _hasQueuedDelay;
        private int _crossfadeRemaining;
        private int _crossfadeTotal;

        public int CapacityFrames { get { return _capacityFrames; } }
        public int CurrentDelayFrames { get { return _hasQueuedDelay ? _queuedDelayFrames : _pendingDelayFrames; } }

        public DelayRingBuffer(int capacityFrames, int channels)
        {
            if (capacityFrames <= 16) throw new ArgumentOutOfRangeException("capacityFrames");
            if (channels <= 0) throw new ArgumentOutOfRangeException("channels");
            _capacityFrames = capacityFrames;
            _channels = channels;
            _ring = new float[capacityFrames * channels];
            _writeFrame = 0;
            _currentDelayFrames = 0;
            _pendingDelayFrames = 0;
            _queuedDelayFrames = 0;
            _hasQueuedDelay = false;
            _crossfadeRemaining = 0;
            _crossfadeTotal = 1;
        }

        public void Reset(int initialDelayFrames)
        {
            Array.Clear(_ring, 0, _ring.Length);
            _writeFrame = 0;
            int clamped = ClampDelayFrames(initialDelayFrames);
            _currentDelayFrames = clamped;
            _pendingDelayFrames = clamped;
            _queuedDelayFrames = clamped;
            _hasQueuedDelay = false;
            _crossfadeRemaining = 0;
        }

        public void SetDelayFrames(int delayFrames, int crossfadeFrames)
        {
            int clamped = ClampDelayFrames(delayFrames);
            if (_crossfadeRemaining <= 0)
            {
                if (clamped == _pendingDelayFrames) return;
                _pendingDelayFrames = clamped;
                _queuedDelayFrames = clamped;
                _hasQueuedDelay = false;
                _crossfadeTotal = Math.Max(1, crossfadeFrames);
                _crossfadeRemaining = _crossfadeTotal;
            }
            else
            {
                // Queue latest target while finishing active crossfade so rapid scrubbing never snaps abruptly mid-ramp.
                _queuedDelayFrames = clamped;
                _hasQueuedDelay = clamped != _pendingDelayFrames;
                _crossfadeTotal = Math.Max(1, crossfadeFrames);
            }
        }

        public void WriteAndReadDelayed(float[] srcInterleaved, float[] dstInterleaved, int frames)
        {
            if (srcInterleaved == null || dstInterleaved == null || frames <= 0) return;

            int lim = Math.Min(frames, Math.Min(srcInterleaved.Length / _channels, dstInterleaved.Length / _channels));
            for (int f = 0; f < lim; f++)
            {
                int srcBase = f * _channels;
                int wrBase = _writeFrame * _channels;
                for (int c = 0; c < _channels; c++)
                    _ring[wrBase + c] = srcInterleaved[srcBase + c];

                if (_crossfadeRemaining > 0)
                {
                    int oldReadIdx = WrapIndex(_writeFrame - _currentDelayFrames);
                    int newReadIdx = WrapIndex(_writeFrame - _pendingDelayFrames);
                    float t = 1.0f - ((float)_crossfadeRemaining / _crossfadeTotal);
                    int oldBase = oldReadIdx * _channels;
                    int newBase = newReadIdx * _channels;
                    for (int c = 0; c < _channels; c++)
                    {
                        float a = _ring[oldBase + c];
                        float b = _ring[newBase + c];
                        dstInterleaved[srcBase + c] = a + (b - a) * t;
                    }
                    _crossfadeRemaining--;
                    if (_crossfadeRemaining == 0)
                    {
                        _currentDelayFrames = _pendingDelayFrames;
                        if (_hasQueuedDelay && _queuedDelayFrames != _currentDelayFrames)
                        {
                            _pendingDelayFrames = _queuedDelayFrames;
                            _hasQueuedDelay = false;
                            _crossfadeRemaining = _crossfadeTotal;
                        }
                        else
                        {
                            _hasQueuedDelay = false;
                        }
                    }
                }
                else
                {
                    int readIdx = WrapIndex(_writeFrame - _currentDelayFrames);
                    int rdBase = readIdx * _channels;
                    for (int c = 0; c < _channels; c++)
                        dstInterleaved[srcBase + c] = _ring[rdBase + c];
                }

                _writeFrame++;
                if (_writeFrame >= _capacityFrames) _writeFrame = 0;
            }
        }

        private int ClampDelayFrames(int delayFrames)
        {
            int maxSafe = Math.Max(0, _capacityFrames - 4);
            if (delayFrames < 0) return 0;
            if (delayFrames > maxSafe) return maxSafe;
            return delayFrames;
        }

        private int WrapIndex(int idx)
        {
            int r = idx % _capacityFrames;
            return r < 0 ? r + _capacityFrames : r;
        }
    }
}
