using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Presets;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Service;
using BraltiDNS.Service.Engine;
using BraltiDNS.Service.Scm;

namespace BraltiDNS.Tests
{
    public static class ServiceOrchestratorTests
    {
        private sealed class MockScmClient : IScmClient
        {
            private readonly object _sync = new object();
            private readonly Dictionary<string, ScmServiceInfo> _services =
                new Dictionary<string, ScmServiceInfo>(StringComparer.OrdinalIgnoreCase);

            public MockScmClient()
            {
                SetService("BFE", true, ScmServiceState.Running, ScmStartType.AutoStart, 0);
                SetService("WinDivert", true, ScmServiceState.Stopped, ScmStartType.DemandStart, 0);
                SetService("BraltiDnsService", true, ScmServiceState.Running, ScmStartType.DemandStart, 0);
            }

            public void SetService(
                string name,
                bool exists,
                ScmServiceState state,
                ScmStartType startType,
                int lastError)
            {
                lock (_sync)
                {
                    ScmServiceInfo info = new ScmServiceInfo();
                    info.Exists = exists;
                    info.State = state;
                    info.StartType = startType;
                    info.LastError = lastError;
                    _services[name] = info;
                }
            }

            public ScmServiceInfo QueryServiceInfo(string serviceName)
            {
                lock (_sync)
                {
                    ScmServiceInfo existing;
                    if (_services.TryGetValue(serviceName ?? string.Empty, out existing))
                    {
                        ScmServiceInfo copy = new ScmServiceInfo();
                        copy.Exists = existing.Exists;
                        copy.State = existing.State;
                        copy.StartType = existing.StartType;
                        copy.ProcessId = existing.ProcessId;
                        copy.Win32ExitCode = existing.Win32ExitCode;
                        copy.LastError = existing.LastError;
                        return copy;
                    }

                    return new ScmServiceInfo();
                }
            }

            public bool ServiceExists(string serviceName)
            {
                return QueryServiceInfo(serviceName).Exists;
            }

            public int StartService(string serviceName, string[] args)
            {
                return 0;
            }

            public int StopService(string serviceName)
            {
                return 0;
            }

            public bool WaitForState(string serviceName, ScmServiceState targetState, int timeoutMs, int pollIntervalMs)
            {
                return QueryServiceInfo(serviceName).State == targetState;
            }
        }

        private sealed class MockScmSelfConfigurator : IScmSelfConfigurator
        {
            public readonly List<bool> Calls = new List<bool>();
            public int Win32ErrorToReturn { get; set; }

            public bool ConfigurePermanentMode(bool permanentEnabled, out int win32ErrorCode)
            {
                Calls.Add(permanentEnabled);
                win32ErrorCode = Win32ErrorToReturn;
                return Win32ErrorToReturn == 0;
            }
        }

        private sealed class MockEngineProcess : IEngineProcess
        {
            private readonly int _pid;
            private readonly ManualResetEventSlim _exitEvent = new ManualResetEventSlim(false);
            private readonly Action<MockEngineProcess> _onStartReading;
            private int _exitCode;
            private bool _hasExited;
            private bool _disposed;

            public MockEngineProcess(int pid, bool usedConPty, Action<MockEngineProcess> onStartReading)
            {
                _pid = pid;
                UsedConPty = usedConPty;
                _onStartReading = onStartReading;
                StopShouldSucceed = true;
            }

            public int ProcessId
            {
                get { return _pid; }
            }

            public bool HasExited
            {
                get { return _hasExited; }
            }

            public int ExitCode
            {
                get { return _exitCode; }
            }

            public bool UsedConPty { get; private set; }
            public bool CtrlCSent { get; private set; }
            public bool ForceTerminated { get; private set; }
            public bool StopShouldSucceed { get; set; }
            public bool ExitOnCtrlC { get; set; }

            public event Action<string> OutputLineReceived;
            public event Action<int> Exited;

            public void StartReadingOutput()
            {
                if (_onStartReading != null)
                {
                    _onStartReading(this);
                }
            }

            public void EmitOutputLine(string line)
            {
                Action<string> handler = OutputLineReceived;
                if (handler != null)
                {
                    handler(line);
                }
            }

            public void SimulateExit(int exitCode)
            {
                if (_hasExited)
                {
                    return;
                }

                _exitCode = exitCode;
                _hasExited = true;
                _exitEvent.Set();

                Action<int> handler = Exited;
                if (handler != null)
                {
                    handler(exitCode);
                }
            }

            public bool SendCtrlC()
            {
                if (!UsedConPty)
                {
                    return false;
                }

                CtrlCSent = true;
                if (ExitOnCtrlC && StopShouldSucceed)
                {
                    SimulateExit(0);
                }

                return true;
            }

            public void ForceTerminate()
            {
                ForceTerminated = true;
                if (StopShouldSucceed)
                {
                    SimulateExit(1);
                }
            }

            public bool WaitForExit(int timeoutMs)
            {
                if (_hasExited)
                {
                    return true;
                }

                return _exitEvent.Wait(Math.Max(1, Math.Min(timeoutMs, 200)));
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _exitEvent.Dispose();
            }
        }

        private sealed class MockEngineRunner : IEngineRunner
        {
            private readonly object _sync = new object();
            private readonly Queue<Func<int, MockEngineProcess>> _launchQueue =
                new Queue<Func<int, MockEngineProcess>>();
            private readonly HashSet<string> _existingFiles =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            private int _nextPid = 5000;

            public readonly List<string> LaunchedArguments = new List<string>();
            public readonly List<MockEngineProcess> LaunchedProcesses = new List<MockEngineProcess>();
            public int OrphanCleanupCalls { get; private set; }
            public Func<int, MockEngineProcess> DefaultFactory { get; set; }

            public MockEngineRunner(ReadinessOptions paths)
            {
                _existingFiles.Add(paths.EngineExePath);
                _existingFiles.Add(paths.WinDivertDllPath);
                _existingFiles.Add(paths.WinDivertSysPath);

                DefaultFactory = delegate(int pid)
                {
                    MockEngineProcess p = new MockEngineProcess(pid, true, delegate(MockEngineProcess proc)
                    {
                        proc.EmitOutputLine("Filter activated, GoodbyeDPI is now running!");
                    });
                    p.ExitOnCtrlC = true;
                    return p;
                };
            }

            public void SetFileExists(string path, bool exists)
            {
                lock (_sync)
                {
                    if (exists)
                    {
                        _existingFiles.Add(path);
                    }
                    else
                    {
                        _existingFiles.Remove(path);
                    }
                }
            }

            public void EnqueueLaunch(Func<int, MockEngineProcess> factory)
            {
                lock (_sync)
                {
                    _launchQueue.Enqueue(factory);
                }
            }

            public IEngineProcess StartEngine(string executablePath, string arguments, string workingDirectory)
            {
                lock (_sync)
                {
                    LaunchedArguments.Add(arguments);
                    int pid = _nextPid++;
                    Func<int, MockEngineProcess> factory = _launchQueue.Count > 0
                        ? _launchQueue.Dequeue()
                        : DefaultFactory;
                    MockEngineProcess proc = factory(pid);
                    LaunchedProcesses.Add(proc);
                    return proc;
                }
            }

            public int KillOrphanGoodbyedpiProcesses(int trackedPid, int waitMs)
            {
                lock (_sync)
                {
                    OrphanCleanupCalls++;
                    return 0;
                }
            }

            public bool FileExists(string path)
            {
                lock (_sync)
                {
                    return _existingFiles.Contains(path);
                }
            }
        }

        public static void RunAll(Action<string, bool, string> record)
        {
            RunTest(record, "ServiceOrchestrator.CleanStartAndDemandStop", TestCleanStartAndDemandStop);
            RunTest(record, "ServiceOrchestrator.BootStartDoesNotReleaseIdle", TestBootStartDoesNotReleaseIdle);
            RunTest(record, "ServiceOrchestrator.ExternalScmStopSuppressesRetry", TestExternalScmStopSuppressesRetry);
            RunTest(record, "ServiceOrchestrator.UnexpectedExit0Retries3xThenExhausts", TestUnexpectedExit0Retries3xThenExhausts);
            RunTest(record, "ServiceOrchestrator.Continuous60sUptimeResetsRetryCounter", TestContinuous60sUptimeResetsRetryCounter);
            RunTest(record, "ServiceOrchestrator.FatalWin32ErrorsSkipRetry", TestFatalWin32ErrorsSkipRetry);
            RunTest(record, "ServiceOrchestrator.PreFlightValidationChecks", TestPreFlightValidationChecks);
            RunTest(record, "ServiceOrchestrator.CancelRecoveryStopsBackoff", TestCancelRecoveryStopsBackoff);
            RunTest(record, "ServiceOrchestrator.UpdateConfigWhileDisconnectedNoAutoStart", TestUpdateConfigWhileDisconnectedNoAutoStart);
            RunTest(record, "ServiceOrchestrator.UpdateConfigWhileRunningReconfigures", TestUpdateConfigWhileRunningReconfigures);
            RunTest(record, "ServiceOrchestrator.SetPermanentModeTrueAndFalse", TestSetPermanentModeTrueAndFalse);
            RunTest(record, "ServiceOrchestrator.ReleaseIdleDemandAndPausedAutoStart", TestReleaseIdleDemandAndPausedAutoStart);
            RunTest(record, "ServiceOrchestrator.IdleWatchdogTriggersWhenIpcOnlyStopped", TestIdleWatchdogTriggersWhenIpcOnlyStopped);
            RunTest(record, "ServiceOrchestrator.ReadinessFallbackAndEarlyStabilityError", TestReadinessFallbackAndEarlyStabilityError);
            RunTest(record, "ServiceOrchestrator.ReadinessStartupTimeoutWhenWinDivertNotRunning", TestReadinessStartupTimeoutWhenWinDivertNotRunning);
            RunTest(record, "ServiceOrchestrator.ConPtyAnsiStrippingAndJobObject", TestConPtyAnsiStrippingAndJobObject);
            RunTest(record, "ServiceOrchestrator.ConPtyRapidDisposeAndOutput", TestConPtyRapidDisposeAndOutput);
        }

        private static void RunTest(Action<string, bool, string> record, string name, Action body)
        {
            try
            {
                body();
                record(name, true, string.Empty);
            }
            catch (Exception ex)
            {
                record(name, false, ex.ToString());
            }
        }

        private static string CreateTempConfigPath(out string dir)
        {
            dir = Path.Combine(Path.GetTempPath(), "BraltiSvcTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "service_config.json");
        }

        private static void CleanupDir(string dir)
        {
            try
            {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
            catch
            {
            }
        }

        private static OrchestratorOptions CreateFastOptions(out List<int> recordedDelays)
        {
            List<int> delays = new List<int>();
            recordedDelays = delays;

            OrchestratorOptions opts = new OrchestratorOptions();
            opts.BackoffDelaysMs = new int[] { 1000, 3000, 6000 };
            opts.MaxRetries = 3;
            opts.UptimeResetDelayMs = 60000;
            opts.InitialStabilityWindowMs = 25000;
            opts.IdleWatchdogTimeoutMs = 15000;
            opts.IpcStopTimeoutMs = 400;
            opts.ScmStopTimeoutMs = 400;
            opts.GracefulCtrlCWaitMs = 100;
            opts.Readiness.OrphanCleanupTimeoutMs = 100;
            opts.Readiness.FallbackVerifyDelayMs = 80;
            opts.Readiness.WinDivertDeadlineMs = 180;
            opts.Readiness.HardStartupCapMs = 300;
            opts.Readiness.PollIntervalMs = 10;
            opts.Readiness.ErrorTerminateWaitMs = 100;
            opts.Readiness.EngineExePath = @"C:\MockBralti\x86_64\goodbyedpi.exe";
            opts.Readiness.WinDivertDllPath = @"C:\MockBralti\x86_64\WinDivert.dll";
            opts.Readiness.WinDivertSysPath = @"C:\MockBralti\x86_64\WinDivert64.sys";
            opts.Readiness.WorkingDirectory = @"C:\MockBralti\x86_64";

            opts.DelayProvider = delegate(int ms, CancellationToken ct)
            {
                lock (delays)
                {
                    delays.Add(ms);
                }

                // Speed up recovery/watchdog delays while preserving exact requested ms log.
                if (ms == 60000)
                {
                    // Keep uptime reset pending unless cancelled/specifically tested.
                    return Task.Delay(5000, ct);
                }

                return Task.Delay(Math.Min(ms, 20), ct);
            };

            return opts;
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Assertion failed: " + message);
            }
        }

        private static bool WaitUntil(Func<bool> predicate, int timeoutMs)
        {
            int waited = 0;
            while (waited < timeoutMs)
            {
                if (predicate())
                {
                    return true;
                }

                Thread.Sleep(10);
                waited += 10;
            }

            return predicate();
        }

        private static void TestCleanStartAndDemandStop()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                int selfStops = 0;
                opts.OnSelfStopRequested = delegate() { Interlocked.Increment(ref selfStops); };

                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);
                MockScmSelfConfigurator selfCfg = new MockScmSelfConfigurator();
                BoundedLogBuffer log = new BoundedLogBuffer();

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    selfCfg,
                    log,
                    opts))
                {
                    orch.Initialize(true);
                    Assert(orch.StartedIpcOnly, "StartedIpcOnly should be true on --ipc-only.");
                    Assert(orch.DesiredState == DesiredEngineState.Stopped, "Initial DesiredState should be Stopped.");
                    Assert(runner.LaunchedProcesses.Count == 0, "Must not auto-launch engine on --ipc-only.");

                    OrchestratorResult conn = orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert(conn.Success, "ConnectAsync should succeed.");
                    Assert(conn.Status.GetProtectionState() == ProtectionState.Protected, "State should be Protected.");
                    Assert(!orch.StartedIpcOnly, "ConnectAsync must clear StartedIpcOnly.");
                    Assert(orch.DesiredState == DesiredEngineState.Running, "DesiredState should be Running.");
                    Assert(runner.OrphanCleanupCalls == 1, "Pre-launch orphan cleanup should run.");

                    OrchestratorResult disc = orch.DisconnectAsync(true).GetAwaiter().GetResult();
                    Assert(disc.Success, "DisconnectAsync should succeed.");
                    Assert(disc.Status.GetProtectionState() == ProtectionState.Disconnected, "State should be Disconnected.");
                    Assert(orch.CurrentStopReason == StopReason.UserIpc, "StopReason should be UserIpc.");
                    Assert(runner.LaunchedProcesses[0].CtrlCSent, "Graceful Ctrl+C should be sent first.");
                    Assert(disc.SelfStopTriggered && selfStops == 1, "DemandStart Disconnect must trigger self-stop.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestBootStartDoesNotReleaseIdle()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                scm.SetService("BraltiDnsService", true, ScmServiceState.Running, ScmStartType.AutoStart, 0);
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(false);
                    Assert(!orch.StartedIpcOnly, "Boot start should have StartedIpcOnly == false.");
                    Assert(orch.DesiredState == DesiredEngineState.Running, "Boot start should set DesiredState = Running.");
                    Assert(!orch.ShouldReleaseIdle(), "Boot start must not release idle.");
                    Assert(orch.GetStatusSnapshot().PermanentEnabled, "PermanentEnabled should mirror AutoStart.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestExternalScmStopSuppressesRetry()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(false);
                    OrchestratorResult conn = orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert(conn.Status.GetProtectionState() == ProtectionState.Protected, "Should reach Protected.");

                    List<ProtectionState> observed = new List<ProtectionState>();
                    orch.StatusChanged += delegate(StatusSnapshot snap)
                    {
                        lock (observed)
                        {
                            observed.Add(snap.GetProtectionState());
                        }
                    };

                    orch.OnScmStopAsync().GetAwaiter().GetResult();
                    Thread.Sleep(50);

                    Assert(orch.CurrentStopReason == StopReason.ScmStop, "StopReason must be ScmStop.");
                    Assert(orch.DesiredState == DesiredEngineState.Stopped, "DesiredState must be Stopped.");
                    Assert(orch.RetryAttempt == 0, "RetryAttempt must stay 0 on ScmStop.");
                    Assert(!observed.Contains(ProtectionState.Reconnecting), "Must NEVER enter Reconnecting on ScmStop.");
                    Assert(runner.LaunchedProcesses.Count == 1, "Must NEVER relaunch after ScmStop.");
                    Assert(orch.GetStatusSnapshot().StoppedMidSession, "StoppedMidSession should record mid-session SCM stop.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestUnexpectedExit0Retries3xThenExhausts()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                // Initial launch + 3 recovery launches all start then crash with exit 0.
                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    List<StatusSnapshot> transitions = new List<StatusSnapshot>();
                    orch.StatusChanged += delegate(StatusSnapshot s)
                    {
                        lock (transitions)
                        {
                            transitions.Add(s);
                        }
                    };

                    orch.Initialize(true);
                    orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert(orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Protected, "Initial Protected.");

                    // Crash #1 -> Reconnecting 1/3 -> Protected -> Crash #2 -> 2/3 -> Protected -> Crash #3 -> 3/3 -> Protected -> Crash #4 -> Error
                    runner.LaunchedProcesses[0].SimulateExit(0);
                    Assert(WaitUntil(delegate() { return runner.LaunchedProcesses.Count >= 2 && orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Protected; }, 2000), "Retry 1 should relaunch.");
                    runner.LaunchedProcesses[1].SimulateExit(0);
                    Assert(WaitUntil(delegate() { return runner.LaunchedProcesses.Count >= 3 && orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Protected; }, 2000), "Retry 2 should relaunch.");
                    runner.LaunchedProcesses[2].SimulateExit(0);
                    Assert(WaitUntil(delegate() { return runner.LaunchedProcesses.Count >= 4 && orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Protected; }, 2000), "Retry 3 should relaunch.");
                    runner.LaunchedProcesses[3].SimulateExit(0);

                    Assert(WaitUntil(delegate()
                    {
                        return orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Error;
                    }, 2000), "4th unexpected exit must transition to Error.");

                    StatusSnapshot finalSnap = orch.GetStatusSnapshot();
                    Assert(finalSnap.GetErrorCode() == BraltiErrorCode.ERR_RECOVERY_EXHAUSTED, "Error must be ERR_RECOVERY_EXHAUSTED.");
                    Assert(orch.DesiredState == DesiredEngineState.Stopped, "DesiredState must become Stopped after exhaustion.");
                    Assert(runner.LaunchedProcesses.Count == 4, "Total launches must be 1 initial + 3 retries.");

                    List<int> backoffDelays = new List<int>();
                    lock (delays)
                    {
                        for (int i = 0; i < delays.Count; i++)
                        {
                            if (delays[i] != 60000 && delays[i] != 15000)
                            {
                                backoffDelays.Add(delays[i]);
                            }
                        }
                    }

                    Assert(backoffDelays.Count == 3, "Expected 3 backoff delays, got " + backoffDelays.Count);
                    Assert(backoffDelays[0] == 1000 && backoffDelays[1] == 3000 && backoffDelays[2] == 6000,
                        "Expected 1s/3s/6s backoff schedule.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestContinuous60sUptimeResetsRetryCounter()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                opts.UptimeResetDelayMs = 45;
                opts.DelayProvider = delegate(int ms, CancellationToken ct)
                {
                    lock (delays)
                    {
                        delays.Add(ms);
                    }

                    return Task.Delay(ms == 45 ? 45 : 15, ct);
                };

                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();

                    runner.LaunchedProcesses[0].SimulateExit(0);
                    Assert(WaitUntil(delegate()
                    {
                        return runner.LaunchedProcesses.Count >= 2 &&
                               orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Protected;
                    }, 2000), "Retry 1 should restore Protected.");

                    Assert(WaitUntil(delegate() { return orch.RetryAttempt == 0; }, 1000),
                        "Continuous uptime window must reset RetryAttempt to 0.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestFatalWin32ErrorsSkipRetry()
        {
            int[] fatalCodes = new int[] { 2, 577, 654, 1072, 1275, 1753 };
            BraltiErrorCode[] expectedEnums = new BraltiErrorCode[]
            {
                BraltiErrorCode.ERR_DRIVER_MISSING,
                BraltiErrorCode.ERR_DRIVER_SIGNATURE,
                BraltiErrorCode.ERR_DRIVER_INCOMPATIBLE,
                BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE,
                BraltiErrorCode.ERR_DRIVER_BLOCKED_AV,
                BraltiErrorCode.ERR_BFE_DISABLED
            };

            for (int i = 0; i < fatalCodes.Length; i++)
            {
                int nativeCode = fatalCodes[i];
                BraltiErrorCode expectedEnum = expectedEnums[i];
                string tempDir;
                string cfgPath = CreateTempConfigPath(out tempDir);
                try
                {
                    List<int> delays;
                    OrchestratorOptions opts = CreateFastOptions(out delays);
                    MockScmClient scm = new MockScmClient();
                    MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                    runner.EnqueueLaunch(delegate(int pid)
                    {
                        return new MockEngineProcess(pid, true, delegate(MockEngineProcess p)
                        {
                            p.EmitOutputLine("Error opening filter: " + nativeCode + " error");
                        });
                    });

                    using (ServiceOrchestrator orch = new ServiceOrchestrator(
                        new ServiceConfigStore(cfgPath),
                        runner,
                        scm,
                        new MockScmSelfConfigurator(),
                        new BoundedLogBuffer(),
                        opts))
                    {
                        orch.Initialize(true);
                        OrchestratorResult res = orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                        Assert(!res.Success, "Fatal error " + nativeCode + " must fail Connect.");
                        Assert(res.Status.GetProtectionState() == ProtectionState.Error, "State must be Error.");
                        Assert(res.ErrorCode == expectedEnum, "Expected " + expectedEnum + " for native " + nativeCode);
                        Assert(res.NativeErrorCode == nativeCode, "Expected native code " + nativeCode);
                        Assert(runner.LaunchedProcesses[0].ForceTerminated, "Must immediately kill bypassing 20s die().");
                        Assert(runner.LaunchedProcesses.Count == 1, "Must NEVER retry fatal error " + nativeCode);
                    }

                    // Also test fatal error emitted after Protected (during runtime) skips FR-5 retry.
                    MockEngineRunner runtimeRunner = new MockEngineRunner(opts.Readiness);
                    using (ServiceOrchestrator runtimeOrch = new ServiceOrchestrator(
                        new ServiceConfigStore(cfgPath),
                        runtimeRunner,
                        scm,
                        new MockScmSelfConfigurator(),
                        new BoundedLogBuffer(),
                        opts))
                    {
                        runtimeOrch.Initialize(true);
                        runtimeOrch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                        runtimeRunner.LaunchedProcesses[0].EmitOutputLine("Error opening filter: " + nativeCode + " runtime");
                        runtimeRunner.LaunchedProcesses[0].SimulateExit(1);

                        Assert(WaitUntil(delegate()
                        {
                            return runtimeOrch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Error;
                        }, 1500), "Runtime fatal error must enter Error immediately.");
                        Assert(runtimeOrch.GetStatusSnapshot().GetErrorCode() == expectedEnum, "Runtime expected " + expectedEnum);
                        Assert(runtimeRunner.LaunchedProcesses.Count == 1, "Runtime fatal error must skip FR-5 retries.");
                    }
                }
                finally
                {
                    CleanupDir(tempDir);
                }
            }
        }

        private static void TestPreFlightValidationChecks()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);
                ReadinessVerifier verifier = new ReadinessVerifier(runner, scm, new BoundedLogBuffer(), opts.Readiness);

                // All 5 presets x 2 DNS resolvers pass pre-flight
                for (int p = 0; p <= 4; p++)
                {
                    string norm;
                    string yandexArgs = PresetCatalog.ResolveArguments(p, DnsResolverChoice.Yandex, string.Empty);
                    Assert(verifier.RunPreFlight(yandexArgs, out norm) == null, "Preset " + p + " Yandex must pass preflight.");
                    string quad9Args = PresetCatalog.ResolveArguments(p, DnsResolverChoice.Quad9, string.Empty);
                    Assert(verifier.RunPreFlight(quad9Args, out norm) == null, "Preset " + p + " Quad9 must pass preflight.");
                }

                string ignored;
                ReadinessResult badArgs = verifier.RunPreFlight("--blacklist hosts.txt", out ignored);
                Assert(badArgs != null && badArgs.ErrorCode == BraltiErrorCode.ERR_INVALID_ARGS, "Invalid args -> ERR_INVALID_ARGS.");

                runner.SetFileExists(opts.Readiness.EngineExePath, false);
                ReadinessResult missingBin = verifier.RunPreFlight("-5", out ignored);
                Assert(missingBin != null && missingBin.ErrorCode == BraltiErrorCode.ERR_BINARY_MISSING, "Missing exe -> ERR_BINARY_MISSING.");
                runner.SetFileExists(opts.Readiness.EngineExePath, true);

                runner.SetFileExists(opts.Readiness.WinDivertSysPath, false);
                ReadinessResult missingSys = verifier.RunPreFlight("-5", out ignored);
                Assert(missingSys != null && missingSys.ErrorCode == BraltiErrorCode.ERR_DRIVER_MISSING, "Missing sys -> ERR_DRIVER_MISSING.");
                runner.SetFileExists(opts.Readiness.WinDivertSysPath, true);

                scm.SetService("BFE", true, ScmServiceState.Stopped, ScmStartType.DemandStart, 0);
                ReadinessResult bfeStopped = verifier.RunPreFlight("-5", out ignored);
                Assert(bfeStopped != null && bfeStopped.ErrorCode == BraltiErrorCode.ERR_BFE_DISABLED, "Stopped BFE -> ERR_BFE_DISABLED.");
                scm.SetService("BFE", true, ScmServiceState.Running, ScmStartType.AutoStart, 0);

                scm.SetService("WinDivert", true, ScmServiceState.MarkedForDelete, ScmStartType.DemandStart, 1072);
                ReadinessResult wdDeleting = verifier.RunPreFlight("-5", out ignored);
                Assert(wdDeleting != null && wdDeleting.ErrorCode == BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, "WinDivert 1072 -> ERR_SERVICE_MARKED_FOR_DELETE.");
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestCancelRecoveryStopsBackoff()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                ManualResetEventSlim backoffStarted = new ManualResetEventSlim(false);
                opts.DelayProvider = delegate(int ms, CancellationToken ct)
                {
                    if (ms == 1000)
                    {
                        backoffStarted.Set();
                        return Task.Delay(10000, ct);
                    }

                    return Task.Delay(5000, ct);
                };

                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                    runner.LaunchedProcesses[0].SimulateExit(0);

                    Assert(backoffStarted.Wait(1500), "Backoff should begin after exit-0.");
                    Assert(WaitUntil(delegate() { return orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Reconnecting; }, 1000),
                        "Should be in Reconnecting.");

                    OrchestratorResult cancelled = orch.CancelRecoveryAsync().GetAwaiter().GetResult();
                    Assert(cancelled.Success, "CancelRecoveryAsync should succeed.");
                    Assert(cancelled.Status.GetProtectionState() == ProtectionState.Disconnected, "State must be Disconnected.");
                    Assert(orch.DesiredState == DesiredEngineState.Stopped, "DesiredState must be Stopped.");
                    Assert(runner.LaunchedProcesses.Count == 1, "Must not launch another process after CancelRecovery.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestUpdateConfigWhileDisconnectedNoAutoStart()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);
                ServiceConfigStore store = new ServiceConfigStore(cfgPath);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    store,
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    Assert(orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Disconnected, "Starts Disconnected.");

                    OrchestratorResult upd = orch.UpdateConfigAsync(3, "Quad9", string.Empty, true).GetAwaiter().GetResult();
                    Assert(upd.Success, "UpdateConfig should succeed.");
                    Assert(upd.Status.GetProtectionState() == ProtectionState.Disconnected, "G1-ACT-7: Must stay Disconnected.");
                    Assert(upd.Status.ActivePresetIndex == 3, "PresetIndex updated.");
                    Assert(upd.Status.DnsResolver == "Quad9", "DnsResolver updated.");
                    Assert(runner.LaunchedProcesses.Count == 0, "G1-ACT-7: Must NEVER auto-start engine when Disconnected.");

                    ServiceConfig persisted = store.ReadReadOnly();
                    Assert(persisted.PresetIndex == 3 && persisted.DnsResolver == "Quad9", "Config must be persisted to disk.");

                    OrchestratorResult invalidCustom = orch.UpdateConfigAsync(5, "Yandex", "--bl secret.txt", true).GetAwaiter().GetResult();
                    Assert(!invalidCustom.Success, "Invalid custom args must be rejected.");
                    Assert(invalidCustom.ValidationKey == "Settings.CustomArgs.ValRestrictedFlag", "Exact validation key returned.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestUpdateConfigWhileRunningReconfigures()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert(runner.LaunchedProcesses.Count == 1, "Initial launch count 1.");

                    OrchestratorResult upd = orch.UpdateConfigAsync(3, "Quad9", string.Empty, true).GetAwaiter().GetResult();
                    Assert(upd.Success, "Reconfigure UpdateConfig should succeed.");
                    Assert(upd.Status.GetProtectionState() == ProtectionState.Protected, "Should be Protected after restart.");
                    Assert(runner.LaunchedProcesses.Count == 2, "Engine should have restarted cleanly.");
                    Assert(runner.LaunchedArguments[1].IndexOf("-9 --set-ttl 5", StringComparison.Ordinal) >= 0, "New preset args used.");
                    Assert(runner.LaunchedArguments[1].IndexOf("9.9.9.9", StringComparison.Ordinal) >= 0, "Quad9 DNS template applied.");
                    Assert(orch.RetryAttempt == 0, "Reconfigure must not count as crash retry.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestSetPermanentModeTrueAndFalse()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                int selfStops = 0;
                opts.OnSelfStopRequested = delegate() { Interlocked.Increment(ref selfStops); };
                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);
                MockScmSelfConfigurator selfCfg = new MockScmSelfConfigurator();

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    selfCfg,
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);

                    OrchestratorResult enableRes = orch.SetPermanentModeAsync(true).GetAwaiter().GetResult();
                    Assert(enableRes.Success, "SetPermanentMode(true) must succeed.");
                    Assert(enableRes.Status.PermanentEnabled, "PermanentEnabled must be true.");
                    Assert(enableRes.Status.GetProtectionState() == ProtectionState.Protected, "Should auto-start engine if stopped.");
                    Assert(!orch.StartedIpcOnly, "SetPermanentMode(true) clears StartedIpcOnly.");
                    Assert(!orch.ShouldReleaseIdle(), "ShouldReleaseIdle must be false.");

                    OrchestratorResult disableRes = orch.SetPermanentModeAsync(false).GetAwaiter().GetResult();
                    Assert(disableRes.Success, "SetPermanentMode(false) must succeed.");
                    Assert(!disableRes.Status.PermanentEnabled, "PermanentEnabled must be false.");
                    Assert(disableRes.Status.GetProtectionState() == ProtectionState.Disconnected, "FR-10: Engine must be stopped.");
                    Assert(disableRes.SelfStopTriggered && selfStops == 1, "FR-10: Must request service self-stop.");
                    Assert(selfCfg.Calls.Count == 2 && selfCfg.Calls[0] && !selfCfg.Calls[1], "ScmSelfConfigurator called for true then false.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestReleaseIdleDemandAndPausedAutoStart()
        {
            // Case 1: DemandStart woken with --ipc-only
            string tempDir1;
            string cfgPath1 = CreateTempConfigPath(out tempDir1);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                int selfStops = 0;
                opts.OnSelfStopRequested = delegate() { Interlocked.Increment(ref selfStops); };
                MockScmClient scm = new MockScmClient();
                scm.SetService("BraltiDnsService", true, ScmServiceState.Running, ScmStartType.DemandStart, 0);
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath1),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    orch.UpdateConfigAsync(1, "Yandex", string.Empty, true).GetAwaiter().GetResult();
                    Assert(orch.ShouldReleaseIdle(), "M-4: DemandStart --ipc-only offline update must allow ReleaseIdle.");
                    bool released = orch.ReleaseIdleAsync().GetAwaiter().GetResult();
                    Assert(released && selfStops == 1, "DemandStart ReleaseIdle must stop service.");
                }
            }
            finally
            {
                CleanupDir(tempDir1);
            }

            // Case 2: Paused AutoStart woken with --ipc-only solely for offline UpdateConfig (M-4)
            string tempDir2;
            string cfgPath2 = CreateTempConfigPath(out tempDir2);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                int selfStops = 0;
                opts.OnSelfStopRequested = delegate() { Interlocked.Increment(ref selfStops); };
                MockScmClient scm = new MockScmClient();
                scm.SetService("BraltiDnsService", true, ScmServiceState.Running, ScmStartType.AutoStart, 0);
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath2),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    Assert(orch.GetStatusSnapshot().PermanentEnabled, "Paused AutoStart reports PermanentEnabled = true.");
                    orch.UpdateConfigAsync(2, "Quad9", string.Empty, true).GetAwaiter().GetResult();
                    Assert(orch.ShouldReleaseIdle(), "M-4: Paused AutoStart woken with --ipc-only must allow ReleaseIdle.");
                    bool released = orch.ReleaseIdleAsync().GetAwaiter().GetResult();
                    Assert(released && selfStops == 1, "M-4: Paused AutoStart ReleaseIdle must trigger self-stop.");
                }
            }
            finally
            {
                CleanupDir(tempDir2);
            }
        }

        private static void TestIdleWatchdogTriggersWhenIpcOnlyStopped()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                int selfStops = 0;
                ManualResetEventSlim stopEvent = new ManualResetEventSlim(false);
                opts.OnSelfStopRequested = delegate()
                {
                    Interlocked.Increment(ref selfStops);
                    stopEvent.Set();
                };

                MockScmClient scm = new MockScmClient();
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    Assert(stopEvent.Wait(1500), "15s idle-stop watchdog must trigger self-stop when startedIpcOnly && DesiredState == Stopped.");
                    Assert(selfStops == 1, "Self-stop count must be 1.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestReadinessFallbackAndEarlyStabilityError()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                scm.SetService("WinDivert", true, ScmServiceState.Running, ScmStartType.DemandStart, 0);
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                // Silent stdout (simulating buffered Session 0 output) -> WinDivert Running -> fallback Protected + 25s stability tag
                runner.EnqueueLaunch(delegate(int pid)
                {
                    MockEngineProcess p = new MockEngineProcess(pid, false, delegate(MockEngineProcess proc) { });
                    return p;
                });

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    OrchestratorResult res = orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert(res.Success, "Fallback verification should succeed when WinDivert is Running.");
                    Assert(res.Status.GetProtectionState() == ProtectionState.Protected, "Fallback should reach Protected.");

                    // Early unpatched exit (e.g. die() exit 1 within 25s tag) must surface as startup Error without retry!
                    runner.LaunchedProcesses[0].SimulateExit(1);
                    Assert(WaitUntil(delegate() { return orch.GetStatusSnapshot().GetProtectionState() == ProtectionState.Error; }, 1500),
                        "Early fallback exit within 25s stability window must surface as Error.");
                    Assert(runner.LaunchedProcesses.Count == 1, "Early fallback exit must not retry.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestReadinessStartupTimeoutWhenWinDivertNotRunning()
        {
            string tempDir;
            string cfgPath = CreateTempConfigPath(out tempDir);
            try
            {
                List<int> delays;
                OrchestratorOptions opts = CreateFastOptions(out delays);
                MockScmClient scm = new MockScmClient();
                scm.SetService("WinDivert", true, ScmServiceState.Stopped, ScmStartType.DemandStart, 0);
                MockEngineRunner runner = new MockEngineRunner(opts.Readiness);

                runner.EnqueueLaunch(delegate(int pid)
                {
                    return new MockEngineProcess(pid, true, delegate(MockEngineProcess proc) { });
                });

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(cfgPath),
                    runner,
                    scm,
                    new MockScmSelfConfigurator(),
                    new BoundedLogBuffer(),
                    opts))
                {
                    orch.Initialize(true);
                    OrchestratorResult res = orch.ConnectAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert(!res.Success, "Startup without Filter activated and WinDivert Stopped must timeout.");
                    Assert(res.ErrorCode == BraltiErrorCode.ERR_STARTUP_TIMEOUT, "Must return ERR_STARTUP_TIMEOUT.");
                    Assert(runner.LaunchedProcesses[0].ForceTerminated, "Timed out child must be force terminated.");
                }
            }
            finally
            {
                CleanupDir(tempDir);
            }
        }

        private static void TestConPtyAnsiStrippingAndJobObject()
        {
            string ansi = "\x1B]0;GoodbyeDPI\x07\x1B[1;1H\x1B[32mFilter activated, GoodbyeDPI is now running!\x1B[0m\r\n";
            string stripped = ConPtyEngineRunner.StripAnsiSequences(ansi).Trim();
            Assert(stripped == "Filter activated, GoodbyeDPI is now running!",
                "ANSI stripper produced unexpected text: " + stripped);
            Assert(ErrorCodeMapper.IsFilterActivatedLine(stripped), "Stripped line must match IsFilterActivatedLine.");

            Assert(JobObjectGuard.ExtendedLimitInfoSize == 144,
                "x64 JOBOBJECT_EXTENDED_LIMIT_INFORMATION size must be 144 bytes (got " + JobObjectGuard.ExtendedLimitInfoSize + ").");

            using (JobObjectGuard guard = JobObjectGuard.CreateKillOnClose())
            {
                Assert(guard.IsValid, "JobObjectGuard.CreateKillOnClose must produce a valid handle.");
            }
        }

        private static void TestConPtyRapidDisposeAndOutput()
        {
            string cmdPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "cmd.exe");
            string workDir = Environment.GetFolderPath(Environment.SpecialFolder.System);

            for (int i = 0; i < 4; i++)
            {
                BoundedLogBuffer log = new BoundedLogBuffer();
                ConPtyEngineRunner runner = new ConPtyEngineRunner(log);
                using (ManualResetEventSlim seenOutputOrExit = new ManualResetEventSlim(false))
                using (IEngineProcess proc = runner.StartEngine(cmdPath, "/c echo BraltiConPtyOk", workDir))
                {
                    proc.OutputLineReceived += delegate(string line)
                    {
                        if (line.IndexOf("BraltiConPtyOk", StringComparison.Ordinal) >= 0)
                        {
                            seenOutputOrExit.Set();
                        }
                    };
                    proc.Exited += delegate(int code)
                    {
                        seenOutputOrExit.Set();
                    };

                    proc.StartReadingOutput();
                    // Alternate immediate teardown race vs waiting for exit/output.
                    if (i % 2 == 0)
                    {
                        seenOutputOrExit.Wait(3000);
                    }
                }
            }
        }
    }
}
