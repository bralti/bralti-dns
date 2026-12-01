using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BraltiDNS.Core.Logging;

namespace BraltiDNS.Service.Engine
{
    public sealed class ConPtyEngineRunner : IEngineRunner
    {
        private static readonly Regex OscSequenceRegex = new Regex(
            "\x1B\\][^\x07\x1B]*(?:\x07|\x1B\\\\)",
            RegexOptions.Compiled);

        private static readonly Regex CsiSequenceRegex = new Regex(
            "\x1B\\[[0-?]*[ -/]*[@-~]",
            RegexOptions.Compiled);

        private static readonly Regex EscTwoByteRegex = new Regex(
            "\x1B[@-Z\\\\-_]",
            RegexOptions.Compiled);

        private readonly BoundedLogBuffer _logBuffer;

        public ConPtyEngineRunner(BoundedLogBuffer logBuffer)
        {
            _logBuffer = logBuffer;
        }

        public static string StripAnsiSequences(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string cleaned = OscSequenceRegex.Replace(text, string.Empty);
            cleaned = CsiSequenceRegex.Replace(cleaned, string.Empty);
            cleaned = EscTwoByteRegex.Replace(cleaned, string.Empty);

            StringBuilder sb = new StringBuilder(cleaned.Length);
            for (int i = 0; i < cleaned.Length; i++)
            {
                char ch = cleaned[i];
                if (ch == '\x1B' || ch == '\x7F')
                {
                    continue;
                }

                if (ch < 0x20 && ch != '\r' && ch != '\n' && ch != '\t')
                {
                    continue;
                }

                sb.Append(ch);
            }

            return sb.ToString();
        }

        public bool FileExists(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
        }

        public IEngineProcess StartEngine(string executablePath, string arguments, string workingDirectory)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new ArgumentNullException("executablePath");
            }

            ConPtyEngineProcess conPtyProcess;
            string failureReason;
            if (ConPtyEngineProcess.TryStart(
                executablePath,
                arguments ?? string.Empty,
                workingDirectory,
                out conPtyProcess,
                out failureReason))
            {
                LogInfo("Engine started via ConPTY (PID " + conPtyProcess.ProcessId + ").");
                return conPtyProcess;
            }

            LogInfo("ConPTY unavailable (" + failureReason + "); falling back to CreateNoWindow process.");
            return FallbackEngineProcess.Start(
                executablePath,
                arguments ?? string.Empty,
                workingDirectory,
                _logBuffer);
        }

        public int KillOrphanGoodbyedpiProcesses(int trackedPid, int waitMs)
        {
            int effectiveWaitMs = waitMs > 0 ? waitMs : 3000;
            int killedCount = 0;
            List<Process> killedProcesses = new List<Process>();

            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName("goodbyedpi");
            }
            catch
            {
                return 0;
            }

            for (int i = 0; i < processes.Length; i++)
            {
                Process proc = processes[i];
                try
                {
                    if (proc.Id <= 0 || proc.Id == trackedPid)
                    {
                        proc.Dispose();
                        continue;
                    }

                    LogInfo("Terminating orphan goodbyedpi.exe process (PID " + proc.Id + ").");
                    proc.Kill();
                    killedCount++;
                    killedProcesses.Add(proc);
                }
                catch
                {
                    proc.Dispose();
                }
            }

            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < killedProcesses.Count; i++)
            {
                Process proc = killedProcesses[i];
                try
                {
                    int remaining = effectiveWaitMs - (int)sw.ElapsedMilliseconds;
                    if (remaining > 0)
                    {
                        proc.WaitForExit(remaining);
                    }
                }
                catch
                {
                }
                finally
                {
                    proc.Dispose();
                }
            }

            return killedCount;
        }

        private void LogInfo(string message)
        {
            if (_logBuffer != null && !string.IsNullOrEmpty(message))
            {
                _logBuffer.Append("[service] " + message);
            }
        }

        private sealed class ConPtyEngineProcess : IEngineProcess
        {
            private const uint ExtendedStartupInfoPresent = 0x00080000;
            private const uint CreateUnicodeEnvironment = 0x00000400;
            private const uint CreateSuspended = 0x00000004;
            private const uint Infinite = 0xFFFFFFFF;
            private const uint WaitObject0 = 0x00000000;
            private static readonly IntPtr ProcThreadAttributePseudoconsole = new IntPtr(0x00020016);
            private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

            private readonly object _sync = new object();
            private readonly JobObjectGuard _jobGuard;
            private readonly ManualResetEventSlim _readerDoneEvent = new ManualResetEventSlim(false);

            private IntPtr _hPC;
            private IntPtr _inputWriteSide;
            private IntPtr _outputReadSide;
            private IntPtr _hProcess;
            private int _processId;
            private int _readingStarted;
            private int _exitRaised;
            private bool _hasExited;
            private int _exitCode;
            private bool _disposed;
            private Thread _readerThread;
            private Thread _exitThread;

            [StructLayout(LayoutKind.Sequential)]
            private struct Coord
            {
                public short X;
                public short Y;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct SecurityAttributes
            {
                public int nLength;
                public IntPtr lpSecurityDescriptor;
                [MarshalAs(UnmanagedType.Bool)]
                public bool bInheritHandle;
            }

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct StartupInfoW
            {
                public int cb;
                public IntPtr lpReserved;
                public IntPtr lpDesktop;
                public IntPtr lpTitle;
                public int dwX;
                public int dwY;
                public int dwXSize;
                public int dwYSize;
                public int dwXCountChars;
                public int dwYCountChars;
                public int dwFillAttribute;
                public int dwFlags;
                public short wShowWindow;
                public short cbReserved2;
                public IntPtr lpReserved2;
                public IntPtr hStdInput;
                public IntPtr hStdOutput;
                public IntPtr hStdError;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct StartupInfoExW
            {
                public StartupInfoW StartupInfo;
                public IntPtr lpAttributeList;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct ProcessInformation
            {
                public IntPtr hProcess;
                public IntPtr hThread;
                public int dwProcessId;
                public int dwThreadId;
            }

            private ConPtyEngineProcess(
                JobObjectGuard jobGuard,
                IntPtr hPC,
                IntPtr inputWriteSide,
                IntPtr outputReadSide,
                IntPtr hProcess,
                int processId)
            {
                _jobGuard = jobGuard;
                _hPC = hPC;
                _inputWriteSide = inputWriteSide;
                _outputReadSide = outputReadSide;
                _hProcess = hProcess;
                _processId = processId;
            }

            public int ProcessId
            {
                get { return _processId; }
            }

            public bool HasExited
            {
                get
                {
                    lock (_sync)
                    {
                        return _hasExited;
                    }
                }
            }

            public int ExitCode
            {
                get
                {
                    lock (_sync)
                    {
                        return _exitCode;
                    }
                }
            }

            public bool UsedConPty
            {
                get { return true; }
            }

            public event Action<string> OutputLineReceived;
            public event Action<int> Exited;

            public static bool TryStart(
                string executablePath,
                string arguments,
                string workingDirectory,
                out ConPtyEngineProcess engineProcess,
                out string failureReason)
            {
                engineProcess = null;
                failureReason = string.Empty;

                IntPtr inputRead = IntPtr.Zero;
                IntPtr inputWrite = IntPtr.Zero;
                IntPtr outputRead = IntPtr.Zero;
                IntPtr outputWrite = IntPtr.Zero;
                IntPtr hPC = IntPtr.Zero;
                IntPtr attrList = IntPtr.Zero;
                bool attrListInitialized = false;
                JobObjectGuard jobGuard = null;
                ProcessInformation pi = new ProcessInformation();

                try
                {
                    SecurityAttributes sa = new SecurityAttributes();
                    sa.nLength = Marshal.SizeOf(typeof(SecurityAttributes));
                    sa.bInheritHandle = false;

                    if (!CreatePipe(out inputRead, out inputWrite, ref sa, 4096))
                    {
                        failureReason = "CreatePipe(input) failed: " + Marshal.GetLastWin32Error();
                        return false;
                    }

                    if (!CreatePipe(out outputRead, out outputWrite, ref sa, 16384))
                    {
                        failureReason = "CreatePipe(output) failed: " + Marshal.GetLastWin32Error();
                        return false;
                    }

                    Coord consoleSize = new Coord();
                    consoleSize.X = 120;
                    consoleSize.Y = 30;

                    int hr;
                    try
                    {
                        hr = CreatePseudoConsole(consoleSize, inputRead, outputWrite, 0, out hPC);
                    }
                    catch (EntryPointNotFoundException)
                    {
                        failureReason = "CreatePseudoConsole API not present on this OS.";
                        return false;
                    }

                    // Close ends handed off to ConPTY so ReadFile hits EOF cleanly on process exit.
                    SafeCloseHandle(ref inputRead);
                    SafeCloseHandle(ref outputWrite);

                    if (hr != 0 || hPC == IntPtr.Zero)
                    {
                        failureReason = "CreatePseudoConsole failed with HRESULT 0x" + hr.ToString("X8");
                        return false;
                    }

                    IntPtr lpSize = IntPtr.Zero;
                    InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref lpSize);
                    if (lpSize == IntPtr.Zero)
                    {
                        failureReason = "InitializeProcThreadAttributeList size query failed.";
                        return false;
                    }

                    attrList = Marshal.AllocHGlobal(lpSize);
                    if (!InitializeProcThreadAttributeList(attrList, 1, 0, ref lpSize))
                    {
                        failureReason = "InitializeProcThreadAttributeList failed: " + Marshal.GetLastWin32Error();
                        return false;
                    }

                    attrListInitialized = true;

                    if (!UpdateProcThreadAttribute(
                        attrList,
                        0,
                        ProcThreadAttributePseudoconsole,
                        hPC,
                        (IntPtr)IntPtr.Size,
                        IntPtr.Zero,
                        IntPtr.Zero))
                    {
                        failureReason = "UpdateProcThreadAttribute failed: " + Marshal.GetLastWin32Error();
                        return false;
                    }

                    StartupInfoExW startupInfo = new StartupInfoExW();
                    startupInfo.StartupInfo.cb = Marshal.SizeOf(typeof(StartupInfoExW));
                    startupInfo.lpAttributeList = attrList;

                    string cmdLineText = string.IsNullOrWhiteSpace(arguments)
                        ? "\"" + executablePath + "\""
                        : "\"" + executablePath + "\" " + arguments;
                    StringBuilder cmdLine = new StringBuilder(cmdLineText);
                    string workDir = string.IsNullOrWhiteSpace(workingDirectory) ? null : workingDirectory;

                    bool created = CreateProcessW(
                        executablePath,
                        cmdLine,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        false,
                        ExtendedStartupInfoPresent | CreateUnicodeEnvironment | CreateSuspended,
                        IntPtr.Zero,
                        workDir,
                        ref startupInfo,
                        out pi);

                    if (!created || pi.hProcess == IntPtr.Zero)
                    {
                        failureReason = "CreateProcessW failed: " + Marshal.GetLastWin32Error();
                        return false;
                    }

                    jobGuard = JobObjectGuard.CreateKillOnClose();
                    jobGuard.AssignProcessOrThrow(pi.hProcess);

                    if (ResumeThread(pi.hThread) == 0xFFFFFFFF)
                    {
                        failureReason = "ResumeThread failed: " + Marshal.GetLastWin32Error();
                        TerminateProcess(pi.hProcess, 1);
                        return false;
                    }

                    SafeCloseHandle(ref pi.hThread);

                    engineProcess = new ConPtyEngineProcess(
                        jobGuard,
                        hPC,
                        inputWrite,
                        outputRead,
                        pi.hProcess,
                        pi.dwProcessId);

                    // Transfer ownership cleanly so finally does not close active handles.
                    jobGuard = null;
                    hPC = IntPtr.Zero;
                    inputWrite = IntPtr.Zero;
                    outputRead = IntPtr.Zero;
                    pi.hProcess = IntPtr.Zero;
                    return true;
                }
                catch (Exception ex)
                {
                    failureReason = ex.Message;
                    if (pi.hProcess != IntPtr.Zero)
                    {
                        try
                        {
                            TerminateProcess(pi.hProcess, 1);
                        }
                        catch
                        {
                        }
                    }

                    return false;
                }
                finally
                {
                    if (attrListInitialized && attrList != IntPtr.Zero)
                    {
                        DeleteProcThreadAttributeList(attrList);
                    }

                    if (attrList != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(attrList);
                    }

                    SafeCloseHandle(ref pi.hThread);
                    SafeCloseHandle(ref pi.hProcess);
                    SafeCloseHandle(ref inputRead);
                    SafeCloseHandle(ref inputWrite);
                    SafeCloseHandle(ref outputRead);
                    SafeCloseHandle(ref outputWrite);

                    if (hPC != IntPtr.Zero)
                    {
                        ClosePseudoConsole(hPC);
                    }

                    if (jobGuard != null)
                    {
                        jobGuard.Dispose();
                    }
                }
            }

            public void StartReadingOutput()
            {
                if (Interlocked.Exchange(ref _readingStarted, 1) != 0)
                {
                    return;
                }

                Thread readerThread = new Thread(ReadConPtyOutputLoop);
                readerThread.IsBackground = true;
                readerThread.Name = "BraltiConPtyReader-" + _processId;

                Thread exitThread = new Thread(WaitProcessExitLoop);
                exitThread.IsBackground = true;
                exitThread.Name = "BraltiProcessWait-" + _processId;

                lock (_sync)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    _readerThread = readerThread;
                    _exitThread = exitThread;
                }

                readerThread.Start();
                exitThread.Start();
            }

            public bool SendCtrlC()
            {
                IntPtr writeHandle;
                lock (_sync)
                {
                    if (_disposed || _hasExited || _inputWriteSide == IntPtr.Zero)
                    {
                        return false;
                    }

                    writeHandle = _inputWriteSide;
                }

                byte[] ctrlC = new byte[] { 0x03 };
                uint bytesWritten;
                return WriteFile(writeHandle, ctrlC, 1, out bytesWritten, IntPtr.Zero) && bytesWritten == 1;
            }

            public void ForceTerminate()
            {
                IntPtr procHandle;
                lock (_sync)
                {
                    if (_disposed || _hasExited || _hProcess == IntPtr.Zero)
                    {
                        return;
                    }

                    procHandle = _hProcess;
                }

                TerminateProcess(procHandle, 1);
            }

            public bool WaitForExit(int timeoutMs)
            {
                IntPtr procHandle;
                lock (_sync)
                {
                    if (_hasExited)
                    {
                        return true;
                    }

                    if (_disposed || _hProcess == IntPtr.Zero)
                    {
                        return false;
                    }

                    procHandle = _hProcess;
                }

                uint waitMs = timeoutMs < 0 ? Infinite : (uint)timeoutMs;
                uint waitResult = WaitForSingleObject(procHandle, waitMs);
                return waitResult == WaitObject0;
            }

            public void Dispose()
            {
                IntPtr hPC;
                IntPtr inputWrite;
                IntPtr outputRead;
                IntPtr hProcess;
                Thread readerThread;
                Thread exitThread;

                lock (_sync)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    _disposed = true;
                    hPC = _hPC;
                    _hPC = IntPtr.Zero;
                    inputWrite = _inputWriteSide;
                    _inputWriteSide = IntPtr.Zero;
                    outputRead = _outputReadSide;
                    _outputReadSide = IntPtr.Zero;
                    hProcess = _hProcess;
                    _hProcess = IntPtr.Zero;
                    readerThread = _readerThread;
                    _readerThread = null;
                    exitThread = _exitThread;
                    _exitThread = null;
                }

                SafeCloseHandle(ref inputWrite);

                if (hPC != IntPtr.Zero)
                {
                    ClosePseudoConsole(hPC);
                }

                // Kill job object early so child process + WaitForSingleObject unwind promptly.
                _jobGuard.Dispose();

                if (_readingStarted != 0)
                {
                    try
                    {
                        _readerDoneEvent.Wait(200);
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }

                if (readerThread != null && Thread.CurrentThread != readerThread)
                {
                    try
                    {
                        readerThread.Join(300);
                    }
                    catch
                    {
                    }
                }

                if (exitThread != null && Thread.CurrentThread != exitThread)
                {
                    try
                    {
                        exitThread.Join(300);
                    }
                    catch
                    {
                    }
                }

                SafeCloseHandle(ref outputRead);
                SafeCloseHandle(ref hProcess);

                bool readerStopped = readerThread == null || Thread.CurrentThread == readerThread || !readerThread.IsAlive;
                bool exitStopped = exitThread == null || Thread.CurrentThread == exitThread || !exitThread.IsAlive;
                if (readerStopped && exitStopped)
                {
                    _readerDoneEvent.Dispose();
                }
            }

            private void ReadConPtyOutputLoop()
            {
                byte[] buffer = new byte[4096];
                char[] charBuffer = new char[4096];
                Decoder decoder = Encoding.UTF8.GetDecoder();
                StringBuilder lineAccumulator = new StringBuilder();

                try
                {
                    while (true)
                    {
                        IntPtr readHandle;
                        lock (_sync)
                        {
                            if (_disposed || _outputReadSide == IntPtr.Zero)
                            {
                                break;
                            }

                            readHandle = _outputReadSide;
                        }

                        uint bytesRead;
                        bool ok = ReadFile(readHandle, buffer, (uint)buffer.Length, out bytesRead, IntPtr.Zero);
                        if (!ok || bytesRead == 0)
                        {
                            break;
                        }

                        int charsDecoded = decoder.GetChars(buffer, 0, (int)bytesRead, charBuffer, 0, false);
                        if (charsDecoded > 0)
                        {
                            lineAccumulator.Append(charBuffer, 0, charsDecoded);
                            FlushCompleteLines(lineAccumulator);
                        }
                    }

                    if (lineAccumulator.Length > 0)
                    {
                        EmitSanitizedLine(lineAccumulator.ToString());
                        lineAccumulator.Length = 0;
                    }
                }
                catch
                {
                }
                finally
                {
                    try
                    {
                        _readerDoneEvent.Set();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }
            }

            private void FlushCompleteLines(StringBuilder accumulator)
            {
                while (true)
                {
                    string current = accumulator.ToString();
                    int nlIndex = current.IndexOf('\n');
                    if (nlIndex < 0)
                    {
                        break;
                    }

                    string rawLine = current.Substring(0, nlIndex);
                    accumulator.Remove(0, nlIndex + 1);
                    EmitSanitizedLine(rawLine);
                }
            }

            private void EmitSanitizedLine(string rawLine)
            {
                string stripped = StripAnsiSequences(rawLine).Replace("\r", string.Empty).Trim();
                if (stripped.Length == 0)
                {
                    return;
                }

                Action<string> handler = OutputLineReceived;
                if (handler != null)
                {
                    handler(stripped);
                }
            }

            private void WaitProcessExitLoop()
            {
                try
                {
                    IntPtr procHandle;
                    lock (_sync)
                    {
                        procHandle = _hProcess;
                    }

                    if (procHandle != IntPtr.Zero)
                    {
                        WaitForSingleObject(procHandle, Infinite);
                    }

                    uint nativeExitCode = 0;
                    if (procHandle != IntPtr.Zero)
                    {
                        GetExitCodeProcess(procHandle, out nativeExitCode);
                    }

                    // Allow ConPTY output pipe to drain naturally; if still open after 150ms, close ConPTY.
                    bool readerFinished = true;
                    try
                    {
                        readerFinished = _readerDoneEvent.Wait(150);
                    }
                    catch (ObjectDisposedException)
                    {
                    }

                    if (!readerFinished)
                    {
                        IntPtr pcToClose = IntPtr.Zero;
                        lock (_sync)
                        {
                            if (_hPC != IntPtr.Zero)
                            {
                                pcToClose = _hPC;
                                _hPC = IntPtr.Zero;
                            }
                        }

                        if (pcToClose != IntPtr.Zero)
                        {
                            ClosePseudoConsole(pcToClose);
                            try
                            {
                                _readerDoneEvent.Wait(150);
                            }
                            catch (ObjectDisposedException)
                            {
                            }
                        }
                    }

                    lock (_sync)
                    {
                        _hasExited = true;
                        _exitCode = unchecked((int)nativeExitCode);
                    }

                    if (Interlocked.Exchange(ref _exitRaised, 1) == 0)
                    {
                        Action<int> handler = Exited;
                        if (handler != null)
                        {
                            handler(unchecked((int)nativeExitCode));
                        }
                    }
                }
                catch
                {
                }
            }

            private static void SafeCloseHandle(ref IntPtr handle)
            {
                if (handle != IntPtr.Zero && handle != InvalidHandleValue)
                {
                    CloseHandle(handle);
                }

                handle = IntPtr.Zero;
            }

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool CreatePipe(
                out IntPtr hReadPipe,
                out IntPtr hWritePipe,
                ref SecurityAttributes lpPipeAttributes,
                int nSize);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern int CreatePseudoConsole(
                Coord size,
                IntPtr hInput,
                IntPtr hOutput,
                uint dwFlags,
                out IntPtr phPC);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern void ClosePseudoConsole(IntPtr hPC);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool InitializeProcThreadAttributeList(
                IntPtr lpAttributeList,
                int dwAttributeCount,
                int dwFlags,
                ref IntPtr lpSize);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool UpdateProcThreadAttribute(
                IntPtr lpAttributeList,
                uint dwFlags,
                IntPtr attribute,
                IntPtr lpValue,
                IntPtr cbSize,
                IntPtr lpPreviousValue,
                IntPtr lpReturnSize);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool CreateProcessW(
                string lpApplicationName,
                StringBuilder lpCommandLine,
                IntPtr lpProcessAttributes,
                IntPtr lpThreadAttributes,
                [MarshalAs(UnmanagedType.Bool)] bool bInheritHandles,
                uint dwCreationFlags,
                IntPtr lpEnvironment,
                string lpCurrentDirectory,
                ref StartupInfoExW lpStartupInfo,
                out ProcessInformation lpProcessInformation);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern uint ResumeThread(IntPtr hThread);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool WriteFile(
                IntPtr hFile,
                byte[] lpBuffer,
                uint nNumberOfBytesToWrite,
                out uint lpNumberOfBytesWritten,
                IntPtr lpOverlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool ReadFile(
                IntPtr hFile,
                byte[] lpBuffer,
                uint nNumberOfBytesToRead,
                out uint lpNumberOfBytesRead,
                IntPtr lpOverlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool CloseHandle(IntPtr hObject);
        }

        private sealed class FallbackEngineProcess : IEngineProcess
        {
            private readonly object _sync = new object();
            private readonly Process _process;
            private readonly JobObjectGuard _jobGuard;
            private int _readingStarted;
            private int _exitRaised;
            private bool _disposed;

            private FallbackEngineProcess(Process process, JobObjectGuard jobGuard)
            {
                _process = process;
                _jobGuard = jobGuard;
            }

            public int ProcessId
            {
                get { return _process.Id; }
            }

            public bool HasExited
            {
                get
                {
                    try
                    {
                        return _process.HasExited;
                    }
                    catch
                    {
                        return true;
                    }
                }
            }

            public int ExitCode
            {
                get
                {
                    try
                    {
                        return _process.HasExited ? _process.ExitCode : 0;
                    }
                    catch
                    {
                        return -1;
                    }
                }
            }

            public bool UsedConPty
            {
                get { return false; }
            }

            public event Action<string> OutputLineReceived;
            public event Action<int> Exited;

            public static FallbackEngineProcess Start(
                string executablePath,
                string arguments,
                string workingDirectory,
                BoundedLogBuffer logBuffer)
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = executablePath;
                psi.Arguments = arguments ?? string.Empty;
                psi.WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory)
                    ? Path.GetDirectoryName(executablePath)
                    : workingDirectory;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                Process proc = new Process();
                proc.StartInfo = psi;
                proc.EnableRaisingEvents = true;

                if (!proc.Start())
                {
                    proc.Dispose();
                    throw new Win32Exception("Failed to start fallback engine process.");
                }

                JobObjectGuard jobGuard = JobObjectGuard.CreateKillOnClose();
                int assignErr;
                if (!jobGuard.TryAssignProcess(proc.Handle, out assignErr))
                {
                    if (logBuffer != null)
                    {
                        logBuffer.Append("[service] Warning: JobObject assignment failed on fallback process (Win32 " + assignErr + ").");
                    }
                }

                return new FallbackEngineProcess(proc, jobGuard);
            }

            public void StartReadingOutput()
            {
                if (Interlocked.Exchange(ref _readingStarted, 1) != 0)
                {
                    return;
                }

                _process.OutputDataReceived += OnDataReceived;
                _process.ErrorDataReceived += OnDataReceived;
                _process.Exited += OnProcessExited;

                _process.BeginOutputReadLine();
                _process.BeginErrorReadLine();

                if (_process.HasExited)
                {
                    RaiseExitedSafe();
                }
            }

            public bool SendCtrlC()
            {
                // Fallback non-ConPTY process does not have a pseudo-console Ctrl+C pipe.
                return false;
            }

            public void ForceTerminate()
            {
                try
                {
                    if (!_process.HasExited)
                    {
                        _process.Kill();
                    }
                }
                catch
                {
                }
            }

            public bool WaitForExit(int timeoutMs)
            {
                try
                {
                    return timeoutMs < 0 ? _process.WaitForExit(int.MaxValue) : _process.WaitForExit(timeoutMs);
                }
                catch
                {
                    return true;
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
                }

                try
                {
                    _process.OutputDataReceived -= OnDataReceived;
                    _process.ErrorDataReceived -= OnDataReceived;
                    _process.Exited -= OnProcessExited;
                    _process.Dispose();
                }
                catch
                {
                }

                _jobGuard.Dispose();
            }

            private void OnDataReceived(object sender, DataReceivedEventArgs e)
            {
                if (string.IsNullOrEmpty(e.Data))
                {
                    return;
                }

                string cleaned = StripAnsiSequences(e.Data).Trim();
                if (cleaned.Length == 0)
                {
                    return;
                }

                Action<string> handler = OutputLineReceived;
                if (handler != null)
                {
                    handler(cleaned);
                }
            }

            private void OnProcessExited(object sender, EventArgs e)
            {
                RaiseExitedSafe();
            }

            private void RaiseExitedSafe()
            {
                if (Interlocked.Exchange(ref _exitRaised, 1) != 0)
                {
                    return;
                }

                int exitCode = ExitCode;
                Action<int> handler = Exited;
                if (handler != null)
                {
                    handler(exitCode);
                }
            }
        }
    }
}
