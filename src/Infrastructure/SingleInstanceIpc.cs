using System;
using System.Threading;

namespace MultiSpeakerSync.Infrastructure
{
    public sealed class SingleInstanceIpc : IDisposable
    {
        public const string MutexName = @"Local\MultiSpeakerSyncMutex";
        public const string ShowEventName = @"Local\MultiSpeakerSync_Show";
        public const string ExitEventName = @"Local\MultiSpeakerSync_Exit";

        private Mutex _mutex;
        private EventWaitHandle _showEvent;
        private EventWaitHandle _exitEvent;
        private Thread _listenerThread;
        private volatile bool _disposed;

        public bool IsPrimaryInstance { get; private set; }

        public event Action ShowRequested;
        public event Action ExitRequested;

        public bool TryAcquirePrimary()
        {
            bool createdNew;
            _mutex = new Mutex(true, MutexName, out createdNew);
            IsPrimaryInstance = createdNew;
            if (!createdNew) return false;

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _exitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, ExitEventName);
            // Clear stale exit signal if an installer created it shortly before launching the updated version.
            _exitEvent.Reset();

            _listenerThread = new Thread(ListenLoop) { IsBackground = true, Name = "IpcListener" };
            _listenerThread.Start();
            return true;
        }

        public static bool SignalShowExisting()
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(ShowEventName, out ev))
                {
                    using (ev) { ev.Set(); return true; }
                }
            }
            catch { }
            return false;
        }

        public static bool SignalExitExisting()
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(ExitEventName, out ev))
                {
                    using (ev) { ev.Set(); return true; }
                }
            }
            catch { }
            return false;
        }

        private void ListenLoop()
        {
            try
            {
                var handles = new WaitHandle[] { _showEvent, _exitEvent };
                while (!_disposed)
                {
                    int idx = WaitHandle.WaitAny(handles, 500);
                    if (_disposed) break;
                    if (idx == 0)
                    {
                        Action cb = ShowRequested;
                        if (cb != null) cb();
                    }
                    else if (idx == 1)
                    {
                        Action cb = ExitRequested;
                        if (cb != null) cb();
                        break;
                    }
                }
            }
            catch { }
        }

        public void Dispose()
        {
            _disposed = true;
            try { if (_exitEvent != null) _exitEvent.Set(); } catch { }
            try { if (_listenerThread != null && _listenerThread.IsAlive) _listenerThread.Join(800); } catch { }
            if (_showEvent != null) { try { _showEvent.Dispose(); } catch { } _showEvent = null; }
            if (_exitEvent != null) { try { _exitEvent.Dispose(); } catch { } _exitEvent = null; }
            if (_mutex != null)
            {
                if (IsPrimaryInstance) { try { _mutex.ReleaseMutex(); } catch { } }
                try { _mutex.Dispose(); } catch { }
                _mutex = null;
            }
        }
    }
}
