using System;
using System.Runtime.InteropServices;
using System.Text;
using BraltiDNS.Core.Ipc;

namespace BraltiDNS.Service.Scm
{
    public sealed class ScmSelfConfigurator : IScmSelfConfigurator
    {
        private const uint ScManagerConnect = 0x0001;
        private const uint ServiceChangeConfig = 0x0002;
        private const uint ServiceStart = 0x0010;
        private const uint ServiceNoChange = 0xFFFFFFFF;
        private const uint ServiceAutoStart = 2;
        private const uint ServiceDemandStart = 3;
        private const int ServiceConfigFailureActions = 2;
        private const uint ScActionRestart = 1;
        private const string DependenciesMultiSz = "BFE\0Tcpip\0\0";

        private readonly string _serviceName;

        [StructLayout(LayoutKind.Sequential)]
        private struct ScAction
        {
            public uint Type;
            public uint Delay;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceFailureActions
        {
            public uint dwResetPeriod;
            public IntPtr lpRebootMsg;
            public IntPtr lpCommand;
            public uint cActions;
            public IntPtr lpsaActions;
        }

        public ScmSelfConfigurator()
            : this(IpcSecurityHelper.ServiceName)
        {
        }

        public ScmSelfConfigurator(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                throw new ArgumentNullException("serviceName");
            }

            _serviceName = serviceName;
        }

        public bool ConfigurePermanentMode(bool permanentEnabled, out int win32ErrorCode)
        {
            win32ErrorCode = 0;

            IntPtr scm = OpenSCManagerW(null, null, ScManagerConnect);
            if (scm == IntPtr.Zero)
            {
                win32ErrorCode = Marshal.GetLastWin32Error();
                return false;
            }

            try
            {
                IntPtr svc = OpenServiceW(scm, _serviceName, ServiceChangeConfig | ServiceStart);
                if (svc == IntPtr.Zero)
                {
                    win32ErrorCode = Marshal.GetLastWin32Error();
                    return false;
                }

                try
                {
                    uint targetStartType = permanentEnabled ? ServiceAutoStart : ServiceDemandStart;
                    IntPtr depsPtr = IntPtr.Zero;
                    try
                    {
                        if (permanentEnabled)
                        {
                            byte[] depBytes = Encoding.Unicode.GetBytes(DependenciesMultiSz);
                            depsPtr = Marshal.AllocHGlobal(depBytes.Length);
                            Marshal.Copy(depBytes, 0, depsPtr, depBytes.Length);
                        }

                        // Strictly preserve binPath, service type, error control, and LocalSystem account.
                        bool changed = ChangeServiceConfigW(
                            svc,
                            ServiceNoChange,
                            targetStartType,
                            ServiceNoChange,
                            null,
                            null,
                            IntPtr.Zero,
                            depsPtr,
                            null,
                            null,
                            null);

                        if (!changed)
                        {
                            win32ErrorCode = Marshal.GetLastWin32Error();
                            return false;
                        }
                    }
                    finally
                    {
                        if (depsPtr != IntPtr.Zero)
                        {
                            Marshal.FreeHGlobal(depsPtr);
                        }
                    }

                    if (permanentEnabled)
                    {
                        int recoveryErr = ApplyFailureRecoveryActions(svc);
                        if (recoveryErr != 0)
                        {
                            win32ErrorCode = recoveryErr;
                            return false;
                        }
                    }

                    return true;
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

        private static int ApplyFailureRecoveryActions(IntPtr svc)
        {
            ScAction[] actions = new ScAction[3];
            actions[0].Type = ScActionRestart;
            actions[0].Delay = 3000;
            actions[1].Type = ScActionRestart;
            actions[1].Delay = 5000;
            actions[2].Type = ScActionRestart;
            actions[2].Delay = 10000;

            int actionSize = Marshal.SizeOf(typeof(ScAction));
            IntPtr actionsPtr = Marshal.AllocHGlobal(actionSize * actions.Length);
            IntPtr failurePtr = IntPtr.Zero;

            try
            {
                for (int i = 0; i < actions.Length; i++)
                {
                    IntPtr itemPtr = new IntPtr(actionsPtr.ToInt64() + (long)i * actionSize);
                    Marshal.StructureToPtr(actions[i], itemPtr, false);
                }

                ServiceFailureActions failureActions = new ServiceFailureActions();
                failureActions.dwResetPeriod = 86400;
                failureActions.lpRebootMsg = IntPtr.Zero;
                failureActions.lpCommand = IntPtr.Zero;
                failureActions.cActions = (uint)actions.Length;
                failureActions.lpsaActions = actionsPtr;

                int failureSize = Marshal.SizeOf(typeof(ServiceFailureActions));
                failurePtr = Marshal.AllocHGlobal(failureSize);
                Marshal.StructureToPtr(failureActions, failurePtr, false);

                if (!ChangeServiceConfig2W(svc, ServiceConfigFailureActions, failurePtr))
                {
                    return Marshal.GetLastWin32Error();
                }

                return 0;
            }
            finally
            {
                if (failurePtr != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(failurePtr);
                }

                Marshal.FreeHGlobal(actionsPtr);
            }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenSCManagerW(string machineName, string databaseName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenServiceW(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseServiceHandle(IntPtr hSCObject);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeServiceConfigW(
            IntPtr hService,
            uint dwServiceType,
            uint dwStartType,
            uint dwErrorControl,
            string lpBinaryPathName,
            string lpLoadOrderGroup,
            IntPtr lpdwTagId,
            IntPtr lpDependencies,
            string lpServiceStartName,
            string lpPassword,
            string lpDisplayName);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeServiceConfig2W(
            IntPtr hService,
            int dwInfoLevel,
            IntPtr lpInfo);
    }
}
