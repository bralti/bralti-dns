using System;
using System.Runtime.InteropServices;
using System.Threading;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.SystemIntegration;

namespace BraltiDNS.UI.Services
{
    public sealed class ServiceWatcher : IDisposable
    {
        private const uint ScManagerConnect = 0x0001;
        private const uint ServiceQueryStatus = 0x0004;
        private const uint ServiceNotifyStatusChangeVersion = 2;

        // Valid service-level notify mask: Stopped..Paused | DeletePending (0x0000027F).
        private const uint ServiceNotifyMask = 0x0000027F;

        private const uint ErrorSuccess = 0;
        private const uint ErrorServiceDoesNotExist = 1060;
        private const uint ErrorServiceMarkedForDelete = 1072;
        private const uint ErrorServiceNotifyClientLagging = 1294;

        private const uint WaitObject0 = 0x00000000;
        private const uint WaitIoCompletion = 0x000000C0;
        private const uint WaitTimeout = 0x00000102;
        private const uint WaitFailed = 0xFFFFFFFF;
        private const uint Infinite = 0xFFFFFFFF;
        private const uint MissingServiceRetryMs = 5000;

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceStatusProcess
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
            public uint dwProcessId;
            public uint dwServiceFlags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ServiceNotify2W
        {
            public uint dwVersion;
            public IntPtr pfnNotifyCallback;
            public IntPtr pContext;
            public uint dwNotificationStatus;
            public ServiceStatusProcess ServiceStatus;
            public uint dwNotificationTriggered;
            public IntPtr pszServiceNames;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void ScNotifyCallback(IntPtr pParameter);

        private readonly string _serviceName;
        private readonly IScmClient _scmClient;
        private readonly object _sync = new object();
        private readonly ScNotifyCallback _callbackDelegate;

        private IntPtr _stopEventHandle;
        private Thread _workerThread;
        private bool _apcFired;
        private uint _lastNotificationStatus;
        private bool _started;
        private bool _disposed;

        public ServiceWatcher(IScmClient scmClient)
            : this(IpcSecurityHelper.ServiceName, scmClient)
        {
        }

        public ServiceWatcher(string serviceName, IScmClient scmClient)
        {
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                throw new ArgumentNullException("serviceName");
            }

            if (scmClient == null)
            {
                throw new ArgumentNullException("scmClient");
            }

            _serviceName = serviceName;
            _scmClient = scmClient;
            _callbackDelegate = new ScNotifyCallback(OnServiceNotifyApc);
        }

        public event EventHandler<ScmServiceInfo> ServiceChanged;

        public void Start()
        {
            lock (_sync)
            {
                if (_disposed || _started)
                {
                    return;
                }

                _stopEventHandle = CreateEventW(IntPtr.Zero, true, false, null);
                if (_stopEventHandle == IntPtr.Zero)
                {
                    return;
                }

                _started = true;
                _workerThread = new Thread(WatcherLoop);
                _workerThread.IsBackground = true;
                _workerThread.Name = "BraltiDNS.ServiceWatcher";
                _workerThread.Start();
            }
        }

        public void Stop()
        {
            Thread threadToJoin = null;
            lock (_sync)
            {
                if (!_started)
                {
                    return;
                }

                _started = false;
                if (_stopEventHandle != IntPtr.Zero)
                {
                    SetEvent(_stopEventHandle);
                }

                threadToJoin = _workerThread;
            }

            if (threadToJoin != null && threadToJoin.IsAlive && Thread.CurrentThread != threadToJoin)
            {
                try
                {
                    threadToJoin.Join(2000);
                }
                catch
                {
                }
            }

            lock (_sync)
            {
                if (_stopEventHandle != IntPtr.Zero)
                {
                    CloseHandle(_stopEventHandle);
                    _stopEventHandle = IntPtr.Zero;
                }

                _workerThread = null;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Stop();
        }

        private void WatcherLoop()
        {
            IntPtr pNotifyBuffer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(ServiceNotify2W)));
            IntPtr hScm = IntPtr.Zero;
            IntPtr hService = IntPtr.Zero;

            try
            {
                while (!IsStopping())
                {
                    if (hScm == IntPtr.Zero)
                    {
                        hScm = OpenSCManagerW(null, null, ScManagerConnect);
                        if (hScm == IntPtr.Zero)
                        {
                            if (WaitAlertable(MissingServiceRetryMs) == WaitObject0)
                            {
                                break;
                            }

                            continue;
                        }
                    }

                    if (hService == IntPtr.Zero)
                    {
                        hService = OpenServiceW(hScm, _serviceName, ServiceQueryStatus);
                        if (hService == IntPtr.Zero)
                        {
                            if (WaitAlertable(MissingServiceRetryMs) == WaitObject0)
                            {
                                break;
                            }

                            continue;
                        }
                    }

                    _apcFired = false;
                    _lastNotificationStatus = ErrorSuccess;

                    PrepareNotifyBuffer(pNotifyBuffer);
                    uint notifyResult = NotifyServiceStatusChangeW(hService, ServiceNotifyMask, pNotifyBuffer);

                    if (notifyResult == ErrorServiceNotifyClientLagging)
                    {
                        CloseServiceHandle(hService);
                        hService = IntPtr.Zero;
                        RaiseCurrentServiceInfo();
                        continue;
                    }

                    if (notifyResult != ErrorSuccess)
                    {
                        CloseServiceHandle(hService);
                        hService = IntPtr.Zero;

                        if (notifyResult == ErrorServiceMarkedForDelete || notifyResult == ErrorServiceDoesNotExist)
                        {
                            RaiseCurrentServiceInfo();
                        }

                        if (WaitAlertable(MissingServiceRetryMs) == WaitObject0)
                        {
                            break;
                        }

                        continue;
                    }

                    // Block cleanly in alertable wait state (0.00% idle CPU) until APC or stop signal.
                    while (!IsStopping() && !_apcFired)
                    {
                        uint waitResult = WaitAlertable(Infinite);
                        if (waitResult == WaitObject0 || waitResult == WaitFailed)
                        {
                            return;
                        }

                        if (waitResult == WaitIoCompletion)
                        {
                            if (_apcFired)
                            {
                                break;
                            }
                        }
                        else if (waitResult == WaitTimeout)
                        {
                            break;
                        }
                    }

                    if (IsStopping())
                    {
                        break;
                    }

                    if (_lastNotificationStatus == ErrorServiceMarkedForDelete ||
                        _lastNotificationStatus == ErrorServiceDoesNotExist)
                    {
                        CloseServiceHandle(hService);
                        hService = IntPtr.Zero;
                    }

                    RaiseCurrentServiceInfo();
                }
            }
            catch
            {
                // Keep watcher resilient; shutdown exits cleanly.
            }
            finally
            {
                if (hService != IntPtr.Zero)
                {
                    CloseServiceHandle(hService);
                }

                if (hScm != IntPtr.Zero)
                {
                    CloseServiceHandle(hScm);
                }

                if (pNotifyBuffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(pNotifyBuffer);
                }

                GC.KeepAlive(_callbackDelegate);
            }
        }

        private void PrepareNotifyBuffer(IntPtr pNotifyBuffer)
        {
            ServiceNotify2W notify = new ServiceNotify2W();
            notify.dwVersion = ServiceNotifyStatusChangeVersion;
            notify.pfnNotifyCallback = Marshal.GetFunctionPointerForDelegate(_callbackDelegate);
            notify.pContext = IntPtr.Zero;
            notify.dwNotificationStatus = 0;
            notify.dwNotificationTriggered = 0;
            notify.pszServiceNames = IntPtr.Zero;
            Marshal.StructureToPtr(notify, pNotifyBuffer, false);
        }

        private void OnServiceNotifyApc(IntPtr pParameter)
        {
            if (pParameter != IntPtr.Zero)
            {
                try
                {
                    ServiceNotify2W notify = (ServiceNotify2W)Marshal.PtrToStructure(pParameter, typeof(ServiceNotify2W));
                    _lastNotificationStatus = notify.dwNotificationStatus;
                    if (notify.pszServiceNames != IntPtr.Zero)
                    {
                        LocalFree(notify.pszServiceNames);
                    }
                }
                catch
                {
                }
            }

            _apcFired = true;
        }

        private void RaiseCurrentServiceInfo()
        {
            try
            {
                ScmServiceInfo info = _scmClient.QueryServiceInfo(_serviceName);
                EventHandler<ScmServiceInfo> handler = ServiceChanged;
                if (handler != null)
                {
                    handler(this, info);
                }
            }
            catch
            {
            }
        }

        private uint WaitAlertable(uint timeoutMs)
        {
            IntPtr handle = _stopEventHandle;
            if (handle == IntPtr.Zero)
            {
                return WaitObject0;
            }

            return WaitForSingleObjectEx(handle, timeoutMs, true);
        }

        private bool IsStopping()
        {
            lock (_sync)
            {
                return _disposed || !_started || _stopEventHandle == IntPtr.Zero;
            }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenSCManagerW(string machineName, string databaseName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenServiceW(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint NotifyServiceStatusChangeW(
            IntPtr hService,
            uint dwNotifyMask,
            IntPtr pNotifyBuffer);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseServiceHandle(IntPtr hSCObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateEventW(
            IntPtr lpEventAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool bManualReset,
            [MarshalAs(UnmanagedType.Bool)] bool bInitialState,
            string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObjectEx(
            IntPtr hHandle,
            uint dwMilliseconds,
            [MarshalAs(UnmanagedType.Bool)] bool bAlertable);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr hMem);
    }
}
