using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BraltiDNS.Core.SystemIntegration
{
    public static class MemoryTrimmer
    {
        public static void TrimCurrentProcessWorkingSet(bool triggerGc)
        {
            try
            {
                if (triggerGc)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                using (Process current = Process.GetCurrentProcess())
                {
                    if (!EmptyWorkingSet(current.Handle))
                    {
                        SetProcessWorkingSetSize(current.Handle, new IntPtr(-1), new IntPtr(-1));
                    }
                }
            }
            catch
            {
                // Best-effort memory trim; never disrupt lifecycle on failure.
            }
        }

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(
            IntPtr hProcess,
            IntPtr dwMinimumWorkingSetSize,
            IntPtr dwMaximumWorkingSetSize);
    }
}
