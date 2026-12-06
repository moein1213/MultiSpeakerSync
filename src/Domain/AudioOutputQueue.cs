using System;

namespace MultiSpeakerSync.Domain
{
    // Lock-free single-thread circular frame FIFO preserving leftover resampled frames when WASAPI avail < outFrames.
    public sealed class AudioOutputQueue
    {
        private readonly float[] _buf;
        private readonly int _capacityFrames;
        private readonly int _channels;
        private int _head;
        private int _tail;
        private int _countFrames;

        public int BufferedFrames { get { return _countFrames; } }
        public int CapacityFrames { get { return _capacityFrames; } }

        public AudioOutputQueue(int capacityFrames, int channels)
        {
            if (capacityFrames <= 0) throw new ArgumentOutOfRangeException("capacityFrames");
            if (channels <= 0) throw new ArgumentOutOfRangeException("channels");
            _capacityFrames = capacityFrames;
            _channels = channels;
            _buf = new float[capacityFrames * channels];
        }

        public void Clear()
        {
            _head = 0;
            _tail = 0;
            _countFrames = 0;
        }

        // Appends frames; if capacity is exceeded (extreme stall), drops oldest excess frames cleanly without losing newest timing.
        public void Enqueue(float[] srcInterleaved, int frames)
        {
            if (srcInterleaved == null || frames <= 0) return;
            int lim = Math.Min(frames, srcInterleaved.Length / _channels);
            if (lim <= 0) return;

            if (lim >= _capacityFrames)
            {
                int skip = lim - _capacityFrames;
                _head = 0;
                _tail = _capacityFrames % _capacityFrames;
                _countFrames = _capacityFrames;
                Array.Copy(srcInterleaved, skip * _channels, _buf, 0, _capacityFrames * _channels);
                return;
            }

            int overflow = (_countFrames + lim) - _capacityFrames;
            if (overflow > 0)
            {
                _head = (_head + overflow) % _capacityFrames;
                _countFrames -= overflow;
            }

            int firstPart = Math.Min(lim, _capacityFrames - _tail);
            Array.Copy(srcInterleaved, 0, _buf, _tail * _channels, firstPart * _channels);
            int secondPart = lim - firstPart;
            if (secondPart > 0)
                Array.Copy(srcInterleaved, firstPart * _channels, _buf, 0, secondPart * _channels);

            _tail = (_tail + lim) % _capacityFrames;
            _countFrames += lim;
        }

        public int Dequeue(float[] dstInterleaved, int maxFrames)
        {
            if (dstInterleaved == null || maxFrames <= 0 || _countFrames == 0) return 0;
            int take = Math.Min(_countFrames, Math.Min(maxFrames, dstInterleaved.Length / _channels));
            if (take <= 0) return 0;

            int firstPart = Math.Min(take, _capacityFrames - _head);
            Array.Copy(_buf, _head * _channels, dstInterleaved, 0, firstPart * _channels);
            int secondPart = take - firstPart;
            if (secondPart > 0)
                Array.Copy(_buf, 0, dstInterleaved, firstPart * _channels, secondPart * _channels);

            _head = (_head + take) % _capacityFrames;
            _countFrames -= take;
            return take;
        }

        public void DropFrames(int framesToDrop)
        {
            if (framesToDrop <= 0 || _countFrames == 0) return;
            int drop = Math.Min(_countFrames, framesToDrop);
            _head = (_head + drop) % _capacityFrames;
            _countFrames -= drop;
        }
    }
}
