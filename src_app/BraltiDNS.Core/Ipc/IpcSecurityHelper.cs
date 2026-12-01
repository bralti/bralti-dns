using System;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace BraltiDNS.Core.Ipc
{
    public static class IpcSecurityHelper
    {
        public const string ServiceName = "BraltiDnsService";
        public const string PipeName = "BraltiDNS_IPC_v1";
        public const string FullPipePath = @"\\.\pipe\BraltiDNS_IPC_v1";
        public const string ServiceSddl =
            "D:(A;;CCDCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCRPWPLO;;;IU)";

        public const int DefaultMaxPipeInstances = 4;
        public const int DefaultOutBufferSize = 32768;
        public const int DefaultInBufferSize = 8192;

        private const uint PipeAccessDuplex = 0x00000003;
        private const uint FileFlagOverlapped = 0x40000000;
        private const uint FileFlagFirstPipeInstance = 0x00080000;
        private const uint PipeTypeByte = 0x00000000;
        private const uint PipeReadModeByte = 0x00000000;
        private const uint PipeWait = 0x00000000;
        private const int SeKernelObject = 6;
        private const uint OwnerSecurityInformation = 0x00000001;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct SecurityAttributes
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            [MarshalAs(UnmanagedType.Bool)]
            public bool bInheritHandle;
        }

        public static PipeSecurity CreatePipeSecurity()
        {
            PipeSecurity security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);

            SecurityIdentifier localSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            SecurityIdentifier administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            SecurityIdentifier interactive = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);

            security.AddAccessRule(new PipeAccessRule(
                localSystem,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

            security.AddAccessRule(new PipeAccessRule(
                administrators,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

            // G3-ACT-1: ReadPermissions (READ_CONTROL) is mandatory alongside ReadWrite
            // so non-elevated InteractiveSid clients can call GetSecurityInfo(OWNER_SECURITY_INFORMATION)
            // to verify the pipe owner SID equals LocalSystem before transmitting any RPC frame.
            security.AddAccessRule(new PipeAccessRule(
                interactive,
                PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions,
                AccessControlType.Allow));

            return security;
        }

        public static SafePipeHandle CreateFirstInstanceNamedPipe(
            string pipeName,
            int maxInstances,
            int outBufferSize,
            int inBufferSize,
            PipeSecurity pipeSecurity,
            out int lastWin32Error)
        {
            lastWin32Error = 0;
            if (string.IsNullOrEmpty(pipeName))
            {
                throw new ArgumentNullException("pipeName");
            }

            if (pipeSecurity == null)
            {
                throw new ArgumentNullException("pipeSecurity");
            }

            string fullPath = pipeName.StartsWith(@"\\.\pipe\", StringComparison.OrdinalIgnoreCase)
                ? pipeName
                : @"\\.\pipe\" + pipeName;

            byte[] sdBytes = pipeSecurity.GetSecurityDescriptorBinaryForm();
            GCHandle pinnedSd = GCHandle.Alloc(sdBytes, GCHandleType.Pinned);
            try
            {
                SecurityAttributes sa = new SecurityAttributes();
                sa.nLength = Marshal.SizeOf(typeof(SecurityAttributes));
                sa.lpSecurityDescriptor = pinnedSd.AddrOfPinnedObject();
                sa.bInheritHandle = false;

                IntPtr rawHandle = CreateNamedPipeW(
                    fullPath,
                    PipeAccessDuplex | FileFlagOverlapped | FileFlagFirstPipeInstance,
                    PipeTypeByte | PipeReadModeByte | PipeWait,
                    (uint)maxInstances,
                    (uint)outBufferSize,
                    (uint)inBufferSize,
                    0,
                    ref sa);

                if (rawHandle == IntPtr.Zero || rawHandle == InvalidHandleValue)
                {
                    lastWin32Error = Marshal.GetLastWin32Error();
                    return null;
                }

                return new SafePipeHandle(rawHandle, true);
            }
            finally
            {
                if (pinnedSd.IsAllocated)
                {
                    pinnedSd.Free();
                }
            }
        }

        public static bool TryGetPipeServerProcessId(SafePipeHandle handle, out uint serverPid)
        {
            serverPid = 0;
            if (handle == null || handle.IsInvalid || handle.IsClosed)
            {
                return false;
            }

            uint pid;
            if (!GetNamedPipeServerProcessId(handle, out pid))
            {
                return false;
            }

            serverPid = pid;
            return pid != 0;
        }

        public static bool TryGetKernelObjectOwnerSid(SafeHandle handle, out SecurityIdentifier ownerSid)
        {
            ownerSid = null;
            if (handle == null || handle.IsInvalid || handle.IsClosed)
            {
                return false;
            }

            IntPtr pOwner;
            IntPtr pGroup;
            IntPtr pDacl;
            IntPtr pSacl;
            IntPtr pSecurityDescriptor = IntPtr.Zero;

            try
            {
                uint status = GetSecurityInfo(
                    handle,
                    SeKernelObject,
                    OwnerSecurityInformation,
                    out pOwner,
                    out pGroup,
                    out pDacl,
                    out pSacl,
                    out pSecurityDescriptor);

                if (status != 0 || pOwner == IntPtr.Zero)
                {
                    return false;
                }

                ownerSid = new SecurityIdentifier(pOwner);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            finally
            {
                if (pSecurityDescriptor != IntPtr.Zero)
                {
                    LocalFree(pSecurityDescriptor);
                }
            }
        }

        public static bool IsTrustedPrivilegedOwnerSid(SecurityIdentifier ownerSid)
        {
            if (ownerSid == null)
            {
                return false;
            }

            // Windows LocalSystem (S-1-5-18) assigns TokenOwner = BuiltinAdministrators (S-1-5-32-544)
            // by default when creating kernel objects such as named pipes. Non-elevated UAC processes
            // hold Administrators as deny-only and cannot obtain ownership of either SID.
            return ownerSid.IsWellKnown(WellKnownSidType.LocalSystemSid) ||
                   ownerSid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid);
        }

        public static bool VerifyPipeServerIdentity(
            SafePipeHandle handle,
            uint expectedServicePid,
            bool requireLocalSystemOwner)
        {
            if (handle == null || handle.IsInvalid || handle.IsClosed)
            {
                return false;
            }

            if (expectedServicePid == 0)
            {
                return false;
            }

            uint serverPid;
            if (!TryGetPipeServerProcessId(handle, out serverPid))
            {
                return false;
            }

            if (serverPid != expectedServicePid)
            {
                return false;
            }

            if (requireLocalSystemOwner)
            {
                SecurityIdentifier ownerSid;
                if (!TryGetKernelObjectOwnerSid(handle, out ownerSid) || !IsTrustedPrivilegedOwnerSid(ownerSid))
                {
                    return false;
                }
            }

            return true;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateNamedPipeW(
            string lpName,
            uint dwOpenMode,
            uint dwPipeMode,
            uint nMaxInstances,
            uint nOutBufferSize,
            uint nInBufferSize,
            uint nDefaultTimeOut,
            ref SecurityAttributes lpSecurityAttributes);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(
            SafePipeHandle pipe,
            out uint serverProcessId);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern uint GetSecurityInfo(
            SafeHandle handle,
            int objectType,
            uint securityInfo,
            out IntPtr ppsidOwner,
            out IntPtr ppsidGroup,
            out IntPtr ppDacl,
            out IntPtr ppSacl,
            out IntPtr ppSecurityDescriptor);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr hMem);
    }
}
