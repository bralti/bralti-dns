using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace BraltiDNS.Service.Engine
{
    public sealed class JobObjectGuard : IDisposable
    {
        private const int JobObjectExtendedLimitInformationClass = 9;
        private const uint JobObjectLimitKillOnJobClose = 0x00002000;

        private readonly object _sync = new object();
        private IntPtr _handle;
        private bool _disposed;

        [StructLayout(LayoutKind.Sequential)]
        private struct JobObjectBasicLimitInformation
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JobObjectExtendedLimitInformation
        {
            public JobObjectBasicLimitInformation BasicLimitInformation;
            public IoCounters IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        public static int ExtendedLimitInfoSize
        {
            get { return Marshal.SizeOf(typeof(JobObjectExtendedLimitInformation)); }
        }

        private JobObjectGuard(IntPtr handle)
        {
            _handle = handle;
        }

        public bool IsValid
        {
            get
            {
                lock (_sync)
                {
                    return !_disposed && _handle != IntPtr.Zero;
                }
            }
        }

        public static JobObjectGuard CreateKillOnClose()
        {
            IntPtr jobHandle = CreateJobObjectW(IntPtr.Zero, null);
            if (jobHandle == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObjectW failed.");
            }

            JobObjectExtendedLimitInformation info = new JobObjectExtendedLimitInformation();
            info.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;

            int length = Marshal.SizeOf(typeof(JobObjectExtendedLimitInformation));
            IntPtr buffer = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.StructureToPtr(info, buffer, false);
                if (!SetInformationJobObject(jobHandle, JobObjectExtendedLimitInformationClass, buffer, (uint)length))
                {
                    int err = Marshal.GetLastWin32Error();
                    CloseHandle(jobHandle);
                    throw new Win32Exception(err, "SetInformationJobObject(KILL_ON_JOB_CLOSE) failed.");
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }

            return new JobObjectGuard(jobHandle);
        }

        public bool TryAssignProcess(IntPtr processHandle, out int win32Error)
        {
            win32Error = 0;
            if (processHandle == IntPtr.Zero)
            {
                win32Error = 6; // ERROR_INVALID_HANDLE
                return false;
            }

            lock (_sync)
            {
                if (_disposed || _handle == IntPtr.Zero)
                {
                    win32Error = 6;
                    return false;
                }

                if (!AssignProcessToJobObject(_handle, processHandle))
                {
                    win32Error = Marshal.GetLastWin32Error();
                    return false;
                }

                return true;
            }
        }

        public void AssignProcessOrThrow(IntPtr processHandle)
        {
            int err;
            if (!TryAssignProcess(processHandle, out err))
            {
                throw new Win32Exception(err, "AssignProcessToJobObject failed.");
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                if (_handle != IntPtr.Zero)
                {
                    CloseHandle(_handle);
                    _handle = IntPtr.Zero;
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetInformationJobObject(
            IntPtr hJob,
            int jobObjectInfoClass,
            IntPtr lpJobObjectInfo,
            uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);
    }
}
