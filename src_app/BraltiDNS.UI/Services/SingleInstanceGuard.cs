using System;
using System.Threading;

namespace BraltiDNS.UI.Services
{
    public sealed class SingleInstanceGuard : IDisposable
    {
        public const string MutexName = @"Local\BraltiDNS_SingleInstance_v2";
        public const string RestoreEventName = @"Local\BraltiDNS_RestoreWindow_v2";

        private Mutex _mutex;
        private EventWaitHandle _restoreEvent;
        private ManualResetEvent _stopEvent;
        private Thread _listenerThread;
        private bool _ownsMutex;
        private bool _disposed;

        public event EventHandler RestoreRequested;

        public bool TryAcquireOrSignal(bool isMinimizedLaunch)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("SingleInstanceGuard");
            }

            bool createdNew;
            _mutex = new Mutex(false, MutexName, out createdNew);

            bool acquired = false;
            try
            {
                acquired = _mutex.WaitOne(0, false);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                if (!isMinimizedLaunch)
                {
                    SignalExistingInstance();
                }

                _mutex.Close();
                _mutex = null;
                return false;
            }

            _ownsMutex = true;
            _restoreEvent = new EventWaitHandle(false, EventResetMode.AutoReset, RestoreEventName);
            _stopEvent = new ManualResetEvent(false);

            _listenerThread = new Thread(ListenForRestoreSignals);
            _listenerThread.IsBackground = true;
            _listenerThread.Name = "BraltiDNS.RestoreListener";
            _listenerThread.Start();

            return true;
        }

        public static void SignalExistingInstance()
        {
            try
            {
                EventWaitHandle existing;
                if (EventWaitHandle.TryOpenExisting(RestoreEventName, out existing))
                {
                    using (existing)
                    {
                        existing.Set();
                    }
                }
                else
                {
                    using (EventWaitHandle fallback = new EventWaitHandle(false, EventResetMode.AutoReset, RestoreEventName))
                    {
                        fallback.Set();
                    }
                }
            }
            catch
            {
                // Best-effort restore signal; never crash secondary instance exit.
            }
        }

        private void ListenForRestoreSignals()
        {
            WaitHandle[] handles = new WaitHandle[] { _stopEvent, _restoreEvent };
            while (true)
            {
                try
                {
                    int signaled = WaitHandle.WaitAny(handles);
                    if (signaled == 0 || signaled == WaitHandle.WaitTimeout)
                    {
                        break;
                    }

                    if (signaled == 1)
                    {
                        EventHandler handler = RestoreRequested;
                        if (handler != null)
                        {
                            handler(this, EventArgs.Empty);
                        }
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    break;
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_stopEvent != null)
            {
                try
                {
                    _stopEvent.Set();
                }
                catch
                {
                }
            }

            if (_listenerThread != null && _listenerThread.IsAlive)
            {
                try
                {
                    _listenerThread.Join(1000);
                }
                catch
                {
                }
            }

            if (_restoreEvent != null)
            {
                try
                {
                    _restoreEvent.Close();
                }
                catch
                {
                }

                _restoreEvent = null;
            }

            if (_stopEvent != null)
            {
                try
                {
                    _stopEvent.Close();
                }
                catch
                {
                }

                _stopEvent = null;
            }

            if (_mutex != null)
            {
                if (_ownsMutex)
                {
                    try
                    {
                        _mutex.ReleaseMutex();
                    }
                    catch
                    {
                    }

                    _ownsMutex = false;
                }

                try
                {
                    _mutex.Close();
                }
                catch
                {
                }

                _mutex = null;
            }
        }
    }
}
