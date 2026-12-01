using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Core.Validation;

namespace BraltiDNS.Service.Engine
{
    public sealed class ReadinessOptions
    {
        public ReadinessOptions()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string archDir = Path.Combine(baseDir, "x86_64");
            EngineExePath = Path.Combine(archDir, "goodbyedpi.exe");
            WinDivertDllPath = Path.Combine(archDir, "WinDivert.dll");
            WinDivertSysPath = Path.Combine(archDir, "WinDivert64.sys");
            WorkingDirectory = archDir;
            OrphanCleanupTimeoutMs = 3000;
            FallbackVerifyDelayMs = 1500;
            WinDivertDeadlineMs = 3500;
            HardStartupCapMs = 5000;
            PollIntervalMs = 40;
            ErrorTerminateWaitMs = 1500;
        }

        public string EngineExePath { get; set; }
        public string WinDivertDllPath { get; set; }
        public string WinDivertSysPath { get; set; }
        public string WorkingDirectory { get; set; }
        public int OrphanCleanupTimeoutMs { get; set; }
        public int FallbackVerifyDelayMs { get; set; }
        public int WinDivertDeadlineMs { get; set; }
        public int HardStartupCapMs { get; set; }
        public int PollIntervalMs { get; set; }
        public int ErrorTerminateWaitMs { get; set; }
    }

    public sealed class ReadinessResult
    {
        private ReadinessResult(
            bool success,
            IEngineProcess process,
            BraltiErrorCode errorCode,
            int nativeErrorCode,
            bool usedFallbackVerification,
            string detail)
        {
            Success = success;
            Process = process;
            ErrorCode = errorCode;
            NativeErrorCode = nativeErrorCode;
            UsedFallbackVerification = usedFallbackVerification;
            Detail = detail ?? string.Empty;
        }

        public bool Success { get; private set; }
        public IEngineProcess Process { get; private set; }
        public BraltiErrorCode ErrorCode { get; private set; }
        public int NativeErrorCode { get; private set; }
        public bool UsedFallbackVerification { get; private set; }
        public string Detail { get; private set; }

        public static ReadinessResult Ok(IEngineProcess process, bool usedFallback)
        {
            return new ReadinessResult(
                true,
                process,
                BraltiErrorCode.None,
                0,
                usedFallback,
                string.Empty);
        }

        public static ReadinessResult Fail(BraltiErrorCode errorCode, int nativeErrorCode, string detail)
        {
            return new ReadinessResult(
                false,
                null,
                errorCode,
                nativeErrorCode,
                false,
                detail);
        }
    }

    public sealed class ReadinessVerifier
    {
        private readonly IEngineRunner _engineRunner;
        private readonly IScmClient _scmClient;
        private readonly BoundedLogBuffer _logBuffer;
        private readonly ReadinessOptions _options;

        public ReadinessVerifier(
            IEngineRunner engineRunner,
            IScmClient scmClient,
            BoundedLogBuffer logBuffer,
            ReadinessOptions options)
        {
            if (engineRunner == null)
            {
                throw new ArgumentNullException("engineRunner");
            }

            if (scmClient == null)
            {
                throw new ArgumentNullException("scmClient");
            }

            _engineRunner = engineRunner;
            _scmClient = scmClient;
            _logBuffer = logBuffer;
            _options = options ?? new ReadinessOptions();
        }

        public ReadinessResult RunPreFlight(string resolvedArguments, out string normalizedArgs)
        {
            normalizedArgs = string.Empty;

            ArgumentValidationResult argResult = ArgumentValidator.Validate(resolvedArguments);
            if (!argResult.IsValid)
            {
                return ReadinessResult.Fail(
                    BraltiErrorCode.ERR_INVALID_ARGS,
                    0,
                    argResult.ValidationKey);
            }

            normalizedArgs = argResult.NormalizedArguments;

            if (!_engineRunner.FileExists(_options.EngineExePath))
            {
                return ReadinessResult.Fail(
                    BraltiErrorCode.ERR_BINARY_MISSING,
                    0,
                    "Missing engine binary: " + _options.EngineExePath);
            }

            if (!_engineRunner.FileExists(_options.WinDivertDllPath) ||
                !_engineRunner.FileExists(_options.WinDivertSysPath))
            {
                return ReadinessResult.Fail(
                    BraltiErrorCode.ERR_DRIVER_MISSING,
                    2,
                    "Missing WinDivert.dll or WinDivert64.sys.");
            }

            ScmServiceInfo bfeInfo = _scmClient.QueryServiceInfo("BFE");
            if (bfeInfo == null || !bfeInfo.IsRunning)
            {
                return ReadinessResult.Fail(
                    BraltiErrorCode.ERR_BFE_DISABLED,
                    1753,
                    "Base Filtering Engine (BFE) service is not running.");
            }

            ScmServiceInfo winDivertInfo = _scmClient.QueryServiceInfo("WinDivert");
            if (winDivertInfo != null && winDivertInfo.IsMarkedForDelete)
            {
                return ReadinessResult.Fail(
                    BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE,
                    1072,
                    "WinDivert service is marked for deletion.");
            }

            return null;
        }

        public Task<ReadinessResult> VerifyAndStartAsync(
            string resolvedArguments,
            int trackedPid,
            CancellationToken cancellationToken)
        {
            return Task.Run(
                delegate()
                {
                    return VerifyAndStartCore(resolvedArguments, trackedPid, cancellationToken);
                },
                cancellationToken);
        }

        private ReadinessResult VerifyAndStartCore(
            string resolvedArguments,
            int trackedPid,
            CancellationToken cancellationToken)
        {
            string normalizedArgs;
            ReadinessResult preFlightFailure = RunPreFlight(resolvedArguments, out normalizedArgs);
            if (preFlightFailure != null)
            {
                LogService("Pre-flight failed: " + preFlightFailure.ErrorCode + " (" + preFlightFailure.Detail + ")");
                return preFlightFailure;
            }

            ScmServiceInfo preWinDivert = _scmClient.QueryServiceInfo("WinDivert");
            bool winDivertWasAlreadyRunning = preWinDivert != null && preWinDivert.IsRunning;

            cancellationToken.ThrowIfCancellationRequested();

            _engineRunner.KillOrphanGoodbyedpiProcesses(trackedPid, _options.OrphanCleanupTimeoutMs);
            cancellationToken.ThrowIfCancellationRequested();

            IEngineProcess process = _engineRunner.StartEngine(
                _options.EngineExePath,
                normalizedArgs,
                _options.WorkingDirectory);

            object signalSync = new object();
            bool filterActivated = false;
            bool hasCapturedError = false;
            BraltiErrorCode capturedError = BraltiErrorCode.None;
            int capturedNativeError = 0;
            bool exitedEarly = false;
            int earlyExitCode = 0;

            using (ManualResetEventSlim wakeEvent = new ManualResetEventSlim(false))
            {
                Action<string> onLine = delegate(string line)
                {
                    if (_logBuffer != null)
                    {
                        _logBuffer.Append("[engine] " + line);
                    }

                    if (ErrorCodeMapper.IsFilterActivatedLine(line))
                    {
                        lock (signalSync)
                        {
                            filterActivated = true;
                        }

                        wakeEvent.Set();
                        return;
                    }

                    BraltiErrorCode parsedErr;
                    int parsedNative;
                    if (ErrorCodeMapper.TryParseEngineErrorLine(line, out parsedErr, out parsedNative))
                    {
                        lock (signalSync)
                        {
                            if (!hasCapturedError)
                            {
                                hasCapturedError = true;
                                capturedError = parsedErr;
                                capturedNativeError = parsedNative;
                            }
                        }

                        wakeEvent.Set();
                    }
                };

                Action<int> onExited = delegate(int exitCode)
                {
                    lock (signalSync)
                    {
                        exitedEarly = true;
                        earlyExitCode = exitCode;
                    }

                    wakeEvent.Set();
                };

                process.OutputLineReceived += onLine;
                process.Exited += onExited;
                bool keepProcess = false;

                try
                {
                    process.StartReadingOutput();
                    if (process.HasExited)
                    {
                        lock (signalSync)
                        {
                            exitedEarly = true;
                            earlyExitCode = process.ExitCode;
                        }

                        wakeEvent.Set();
                    }

                    Stopwatch sw = Stopwatch.StartNew();
                    while (true)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            TerminateAndDispose(process);
                            cancellationToken.ThrowIfCancellationRequested();
                        }

                        bool isActivated;
                        bool isErr;
                        BraltiErrorCode errCode;
                        int nativeErr;
                        bool hasExited;
                        int exitCodeCopy;

                        lock (signalSync)
                        {
                            isActivated = filterActivated;
                            isErr = hasCapturedError;
                            errCode = capturedError;
                            nativeErr = capturedNativeError;
                            hasExited = exitedEarly;
                            exitCodeCopy = earlyExitCode;
                        }

                        if (isErr)
                        {
                            // Immediate kill bypassing unpatched 20 s die() sleep.
                            TerminateAndDispose(process);
                            LogService("Startup error from engine output: " + errCode + " (native " + nativeErr + ")");
                            return ReadinessResult.Fail(errCode, nativeErr, "Engine emitted error line.");
                        }

                        if (isActivated)
                        {
                            keepProcess = true;
                            LogService("Engine protection confirmed via primary ConPTY signal.");
                            return ReadinessResult.Ok(process, false);
                        }

                        if (hasExited || process.HasExited)
                        {
                            // Yield briefly once so any final flushed stdout line has a chance to arrive.
                            Thread.Sleep(15);
                            lock (signalSync)
                            {
                                if (hasCapturedError)
                                {
                                    errCode = capturedError;
                                    nativeErr = capturedNativeError;
                                    isErr = true;
                                }
                                else if (!exitedEarly)
                                {
                                    exitCodeCopy = process.ExitCode;
                                }
                            }

                            process.Dispose();
                            if (isErr)
                            {
                                return ReadinessResult.Fail(errCode, nativeErr, "Engine exited with error.");
                            }

                            BraltiErrorCode mappedFromExit = MapUnexpectedStartupExitCode(exitCodeCopy);
                            LogService("Engine exited during startup (exit code " + exitCodeCopy + ", mapped " + mappedFromExit + ").");
                            return ReadinessResult.Fail(mappedFromExit, exitCodeCopy, "Engine exited before filter activation.");
                        }

                        long elapsedMs = sw.ElapsedMilliseconds;
                        if (elapsedMs >= _options.FallbackVerifyDelayMs)
                        {
                            ScmServiceInfo wdInfo = _scmClient.QueryServiceInfo("WinDivert");
                            if (wdInfo != null && wdInfo.IsRunning && !process.HasExited)
                            {
                                if (winDivertWasAlreadyRunning && !cancellationToken.IsCancellationRequested)
                                {
                                    // Extra brief liveness check when another process already held WinDivert pre-launch.
                                    int probeMs = Math.Max(10, Math.Min(_options.PollIntervalMs, 50));
                                    wakeEvent.Reset();
                                    wakeEvent.Wait(probeMs, cancellationToken);
                                }

                                bool abortedNow;
                                lock (signalSync)
                                {
                                    abortedNow = hasCapturedError || exitedEarly;
                                }

                                if (!abortedNow && !process.HasExited)
                                {
                                    keepProcess = true;
                                    LogService("Engine protection confirmed via WinDivert fallback watchdog.");
                                    return ReadinessResult.Ok(process, true);
                                }
                            }

                            if (elapsedMs >= _options.WinDivertDeadlineMs)
                            {
                                TerminateAndDispose(process);
                                LogService("Startup timed out: WinDivert did not reach Running within " + _options.WinDivertDeadlineMs + " ms.");
                                return ReadinessResult.Fail(
                                    BraltiErrorCode.ERR_STARTUP_TIMEOUT,
                                    0,
                                    "WinDivert driver did not start within deadline.");
                            }
                        }

                        if (elapsedMs >= _options.HardStartupCapMs)
                        {
                            TerminateAndDispose(process);
                            LogService("Startup timed out at hard cap (" + _options.HardStartupCapMs + " ms).");
                            return ReadinessResult.Fail(
                                BraltiErrorCode.ERR_STARTUP_TIMEOUT,
                                0,
                                "Startup exceeded 5,000 ms hard cap.");
                        }

                        int nextDeadline = elapsedMs < _options.FallbackVerifyDelayMs
                            ? _options.FallbackVerifyDelayMs - (int)elapsedMs
                            : Math.Min(
                                _options.WinDivertDeadlineMs - (int)elapsedMs,
                                _options.HardStartupCapMs - (int)elapsedMs);
                        int waitSlice = Math.Max(1, Math.Min(_options.PollIntervalMs, Math.Max(1, nextDeadline)));

                        wakeEvent.Reset();
                        bool recheckNow;
                        lock (signalSync)
                        {
                            recheckNow = filterActivated || hasCapturedError || exitedEarly;
                        }

                        if (!recheckNow)
                        {
                            wakeEvent.Wait(waitSlice, cancellationToken);
                        }
                    }
                }
                finally
                {
                    process.OutputLineReceived -= onLine;
                    process.Exited -= onExited;
                    if (!keepProcess)
                    {
                        try
                        {
                            process.Dispose();
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        private void TerminateAndDispose(IEngineProcess process)
        {
            if (process == null)
            {
                return;
            }

            try
            {
                process.ForceTerminate();
                process.WaitForExit(_options.ErrorTerminateWaitMs);
            }
            catch
            {
            }
            finally
            {
                try
                {
                    process.Dispose();
                }
                catch
                {
                }
            }
        }

        private static BraltiErrorCode MapUnexpectedStartupExitCode(int exitCode)
        {
            BraltiErrorCode mapped = ErrorCodeMapper.FromWin32Error(exitCode);
            return mapped == BraltiErrorCode.ERR_UNKNOWN ? BraltiErrorCode.ERR_UNKNOWN : mapped;
        }

        private void LogService(string message)
        {
            if (_logBuffer != null && !string.IsNullOrEmpty(message))
            {
                _logBuffer.Append("[service] " + message);
            }
        }
    }
}
