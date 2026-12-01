using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace BraltiDNS.Core.SystemIntegration
{
    public sealed class Win32ScmClient : IScmClient
    {
        public const int ErrorSuccess = 0;
        public const int ErrorInsufficientBuffer = 122;
        public const int ErrorServiceAlreadyRunning = 1056;
        public const int ErrorServiceDoesNotExist = 1060;
        public const int ErrorServiceNotActive = 1062;
        public const int ErrorServiceMarkedForDelete = 1072;

        private const uint ScManagerConnect = 0x0001;
        private const uint ServiceQueryConfig = 0x0001;
        private const uint ServiceQueryStatus = 0x0004;
        private const uint ServiceStartAccess = 0x0010;
        private const uint ServiceStopAccess = 0x0020;
        private const uint ServiceControlStop = 0x00000001;
        private const int ScStatusProcessInfo = 0;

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

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceStatus
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
        }

        public ScmServiceInfo QueryServiceInfo(string serviceName)
        {
            ScmServiceInfo info = new ScmServiceInfo();
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                info.LastError = ErrorServiceDoesNotExist;
                return info;
            }

            IntPtr scm = OpenSCManagerW(null, null, ScManagerConnect);
            if (scm == IntPtr.Zero)
            {
                info.LastError = Marshal.GetLastWin32Error();
                return info;
            }

            try
            {
                bool hasConfigAccess = true;
                IntPtr svc = OpenServiceW(scm, serviceName, ServiceQueryStatus | ServiceQueryConfig);
                if (svc == IntPtr.Zero)
                {
                    int openErr = Marshal.GetLastWin32Error();
                    if (openErr == ErrorServiceDoesNotExist)
                    {
                        info.Exists = false;
                        info.State = ScmServiceState.NotInstalled;
                        info.LastError = openErr;
                        return info;
                    }

                    if (openErr == ErrorServiceMarkedForDelete)
                    {
                        info.Exists = true;
                        info.State = ScmServiceState.MarkedForDelete;
                        info.LastError = openErr;
                        return info;
                    }

                    hasConfigAccess = false;
                    svc = OpenServiceW(scm, serviceName, ServiceQueryStatus);
                    if (svc == IntPtr.Zero)
                    {
                        int fallbackErr = Marshal.GetLastWin32Error();
                        info.Exists = fallbackErr != ErrorServiceDoesNotExist;
                        info.State = fallbackErr == ErrorServiceMarkedForDelete
                            ? ScmServiceState.MarkedForDelete
                            : ScmServiceState.NotInstalled;
                        info.LastError = fallbackErr;
                        return info;
                    }
                }

                try
                {
                    info.Exists = true;
                    ServiceStatusProcess ssp;
                    int statusErr = QueryProcessStatus(svc, out ssp);
                    if (statusErr != ErrorSuccess)
                    {
                        info.LastError = statusErr;
                        if (statusErr == ErrorServiceMarkedForDelete)
                        {
                            info.State = ScmServiceState.MarkedForDelete;
                        }

                        return info;
                    }

                    info.State = MapNativeState(ssp.dwCurrentState);
                    info.ProcessId = ssp.dwProcessId;
                    info.Win32ExitCode = ssp.dwWin32ExitCode;

                    if (hasConfigAccess)
                    {
                        ScmStartType startType;
                        int cfgErr = QueryStartType(svc, out startType);
                        if (cfgErr == ErrorSuccess)
                        {
                            info.StartType = startType;
                        }
                        else if (cfgErr == ErrorServiceMarkedForDelete)
                        {
                            info.State = ScmServiceState.MarkedForDelete;
                            info.LastError = cfgErr;
                        }
                    }

                    return info;
                }
                finally
                {
                    CloseServiceHandle(svc);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }

        public bool ServiceExists(string serviceName)
        {
            ScmServiceInfo info = QueryServiceInfo(serviceName);
            return info.Exists;
        }

        public int StartService(string serviceName, string[] args)
        {
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                return ErrorServiceDoesNotExist;
            }

            IntPtr scm = OpenSCManagerW(null, null, ScManagerConnect);
            if (scm == IntPtr.Zero)
            {
                return Marshal.GetLastWin32Error();
            }

            try
            {
                IntPtr svc = OpenServiceW(scm, serviceName, ServiceStartAccess);
                if (svc == IntPtr.Zero)
                {
                    return Marshal.GetLastWin32Error();
                }

                try
                {
                    uint argCount = args == null ? 0u : (uint)args.Length;
                    bool started = StartServiceW(svc, argCount, argCount == 0 ? null : args);
                    return started ? ErrorSuccess : Marshal.GetLastWin32Error();
                }
                finally
                {
                    CloseServiceHandle(svc);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }

        public int StopService(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                return ErrorServiceDoesNotExist;
            }

            IntPtr scm = OpenSCManagerW(null, null, ScManagerConnect);
            if (scm == IntPtr.Zero)
            {
                return Marshal.GetLastWin32Error();
            }

            try
            {
                IntPtr svc = OpenServiceW(scm, serviceName, ServiceStopAccess);
                if (svc == IntPtr.Zero)
                {
                    return Marshal.GetLastWin32Error();
                }

                try
                {
                    ServiceStatus status;
                    bool stopped = ControlService(svc, ServiceControlStop, out status);
                    return stopped ? ErrorSuccess : Marshal.GetLastWin32Error();
                }
                finally
                {
                    CloseServiceHandle(svc);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }

        public bool WaitForState(string serviceName, ScmServiceState targetState, int timeoutMs, int pollIntervalMs)
        {
            int effectivePoll = pollIntervalMs > 0 ? pollIntervalMs : 100;
            int effectiveTimeout = timeoutMs >= 0 ? timeoutMs : 0;

            Stopwatch sw = Stopwatch.StartNew();
            while (true)
            {
                ScmServiceInfo info = QueryServiceInfo(serviceName);
                if (info.State == targetState)
                {
                    return true;
                }

                if (sw.ElapsedMilliseconds >= effectiveTimeout)
                {
                    return false;
                }

                int remaining = (int)(effectiveTimeout - sw.ElapsedMilliseconds);
                Thread.Sleep(Math.Min(effectivePoll, Math.Max(1, remaining)));
            }
        }

        private static int QueryProcessStatus(IntPtr svc, out ServiceStatusProcess ssp)
        {
            ssp = new ServiceStatusProcess();
            int size = Marshal.SizeOf(typeof(ServiceStatusProcess));
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                uint bytesNeeded;
                if (!QueryServiceStatusEx(svc, ScStatusProcessInfo, buffer, (uint)size, out bytesNeeded))
                {
                    return Marshal.GetLastWin32Error();
                }

                ssp = (ServiceStatusProcess)Marshal.PtrToStructure(buffer, typeof(ServiceStatusProcess));
                return ErrorSuccess;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static int QueryStartType(IntPtr svc, out ScmStartType startType)
        {
            startType = ScmStartType.Unknown;
            uint bytesNeeded;
            QueryServiceConfigW(svc, IntPtr.Zero, 0, out bytesNeeded);
            int firstErr = Marshal.GetLastWin32Error();
            if (firstErr != ErrorInsufficientBuffer || bytesNeeded == 0)
            {
                return firstErr;
            }

            IntPtr buffer = Marshal.AllocHGlobal((int)bytesNeeded);
            try
            {
                uint actualNeeded;
                if (!QueryServiceConfigW(svc, buffer, bytesNeeded, out actualNeeded))
                {
                    return Marshal.GetLastWin32Error();
                }

                // QUERY_SERVICE_CONFIG layout: offset 0 = dwServiceType (DWORD), offset 4 = dwStartType (DWORD).
                int rawStartType = Marshal.ReadInt32(buffer, 4);
                switch (rawStartType)
                {
                    case 0:
                        startType = ScmStartType.Boot;
                        break;
                    case 1:
                        startType = ScmStartType.System;
                        break;
                    case 2:
                        startType = ScmStartType.AutoStart;
                        break;
                    case 3:
                        startType = ScmStartType.DemandStart;
                        break;
                    case 4:
                        startType = ScmStartType.Disabled;
                        break;
                    default:
                        startType = ScmStartType.Unknown;
                        break;
                }

                return ErrorSuccess;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static ScmServiceState MapNativeState(uint nativeState)
        {
            switch (nativeState)
            {
                case 1:
                    return ScmServiceState.Stopped;
                case 2:
                    return ScmServiceState.StartPending;
                case 3:
                    return ScmServiceState.StopPending;
                case 4:
                    return ScmServiceState.Running;
                case 5:
                    return ScmServiceState.ContinuePending;
                case 6:
                    return ScmServiceState.PausePending;
                case 7:
                    return ScmServiceState.Paused;
                default:
                    return ScmServiceState.NotInstalled;
            }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenSCManagerW(string machineName, string databaseName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenServiceW(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseServiceHandle(IntPtr hSCObject);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryServiceStatusEx(
            IntPtr hService,
            int infoLevel,
            IntPtr lpBuffer,
            uint cbBufSize,
            out uint pcbBytesNeeded);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryServiceConfigW(
            IntPtr hService,
            IntPtr lpServiceConfig,
            uint cbBufSize,
            out uint pcbBytesNeeded);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool StartServiceW(
            IntPtr hService,
            uint dwNumServiceArgs,
            [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)]
            string[] lpServiceArgVectors);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ControlService(
            IntPtr hService,
            uint dwControl,
            out ServiceStatus lpServiceStatus);
    }
}
