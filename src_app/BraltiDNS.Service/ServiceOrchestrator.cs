using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using BraltiDNS.Core;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Presets;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Core.Validation;
using BraltiDNS.Service.Engine;
using BraltiDNS.Service.Scm;

namespace BraltiDNS.Service
{
    public enum DesiredEngineState
    {
        Stopped = 0,
        Running = 1
    }

    public sealed class OrchestratorOptions
    {
        public OrchestratorOptions()
        {
            BackoffDelaysMs = new int[] { 1000, 3000, 6000 };
            MaxRetries = 3;
            RecoveryWindowMs = 30000;
            UptimeResetDelayMs = 60000;
            InitialStabilityWindowMs = 25000;
            IdleWatchdogTimeoutMs = 15000;
            IpcStopTimeoutMs = 5000;
            ScmStopTimeoutMs = 10000;
            GracefulCtrlCWaitMs = 1500;
            Readiness = new ReadinessOptions();
            DelayProvider = delegate(int ms, CancellationToken ct)
            {
                return Task.Delay(ms, ct);
            };
            UtcNowProvider = delegate()
            {
                return DateTime.UtcNow;
            };
        }

        public int[] BackoffDelaysMs { get; set; }
        public int MaxRetries { get; set; }
        public int RecoveryWindowMs { get; set; }
        public int UptimeResetDelayMs { get; set; }
        public int InitialStabilityWindowMs { get; set; }
        public int IdleWatchdogTimeoutMs { get; set; }
        public int IpcStopTimeoutMs { get; set; }
        public int ScmStopTimeoutMs { get; set; }
        public int GracefulCtrlCWaitMs { get; set; }
        public ReadinessOptions Readiness { get; set; }
        public Func<int, CancellationToken, Task> DelayProvider { get; set; }
        public Func<DateTime> UtcNowProvider { get; set; }
        public Action OnSelfStopRequested { get; set; }
    }

    public sealed class OrchestratorResult
    {
        private OrchestratorResult(
            bool success,
            BraltiErrorCode errorCode,
            int nativeErrorCode,
            string validationKey,
            StatusSnapshot status,
            bool selfStopTriggered)
        {
            Success = success;
            ErrorCode = errorCode;
            NativeErrorCode = nativeErrorCode;
            ValidationKey = validationKey ?? string.Empty;
            Status = status;
            SelfStopTriggered = selfStopTriggered;
        }

        public bool Success { get; private set; }
        public BraltiErrorCode ErrorCode { get; private set; }
        public int NativeErrorCode { get; private set; }
        public string ValidationKey { get; private set; }
        public StatusSnapshot Status { get; private set; }
        public bool SelfStopTriggered { get; private set; }

        public static OrchestratorResult Ok(StatusSnapshot status, bool selfStopTriggered)
        {
            return new OrchestratorResult(
                true,
                BraltiErrorCode.None,
                0,
                string.Empty,
                status,
                selfStopTriggered);
        }

        public static OrchestratorResult Fail(
            BraltiErrorCode errorCode,
            int nativeErrorCode,
            string validationKey,
            StatusSnapshot status)
        {
            return new OrchestratorResult(
                false,
                errorCode,
                nativeErrorCode,
                validationKey,
                status,
                false);
        }
    }

    public sealed class ServiceOrchestrator : IDisposable
    {
        private readonly ServiceConfigStore _configStore;
        private readonly IEngineRunner _engineRunner;
        private readonly IScmClient _scmClient;
        private readonly IScmSelfConfigurator _scmSelfConfigurator;
        private readonly BoundedLogBuffer _logBuffer;
        private readonly OrchestratorOptions _options;
        private readonly ReadinessVerifier _readinessVerifier;

        private readonly SemaphoreSlim _commandGate = new SemaphoreSlim(1, 1);
        private readonly object _stateLock = new object();
        private readonly object _ctsLock = new object();

        private ServiceConfig _currentConfig;
        private StatusSnapshot _snapshot;
        private DesiredEngineState _desiredState;
        private StopReason _stopReason;
        private bool _startedIpcOnly;
        private bool _scmStopping;
        private bool _disposed;

        private IEngineProcess _activeProcess;
        private bool _usedFallbackVerification;
        private DateTime _protectedAtUtc;
        private BraltiErrorCode _lastRunningErrorCode;
        private int _lastRunningNativeCode;

        private int _retryAttempt;
        private long _recoveryGeneration;
        private long _protectedEpoch;

        private CancellationTokenSource _connectCts;
        private CancellationTokenSource _recoveryCts;
        private CancellationTokenSource _uptimeCts;
        private CancellationTokenSource _watchdogCts;

        public ServiceOrchestrator(
            ServiceConfigStore configStore,
            IEngineRunner engineRunner,
            IScmClient scmClient,
            IScmSelfConfigurator scmSelfConfigurator,
            BoundedLogBuffer logBuffer,
            OrchestratorOptions options)
        {
            if (configStore == null)
            {
                throw new ArgumentNullException("configStore");
            }

            if (engineRunner == null)
            {
                throw new ArgumentNullException("engineRunner");
            }

            if (scmClient == null)
            {
                throw new ArgumentNullException("scmClient");
            }

            if (scmSelfConfigurator == null)
            {
                throw new ArgumentNullException("scmSelfConfigurator");
            }

            _configStore = configStore;
            _engineRunner = engineRunner;
            _scmClient = scmClient;
            _scmSelfConfigurator = scmSelfConfigurator;
            _logBuffer = logBuffer ?? new BoundedLogBuffer();
            _options = options ?? new OrchestratorOptions();
            _readinessVerifier = new ReadinessVerifier(
                _engineRunner,
                _scmClient,
                _logBuffer,
                _options.Readiness);

            _currentConfig = ServiceConfig.CreateDefault();
            _snapshot = new StatusSnapshot();
            _snapshot.RetryMax = _options.MaxRetries;
            _snapshot.Version = BraltiConstants.AppVersion;
            _desiredState = DesiredEngineState.Stopped;
            _stopReason = StopReason.None;
        }

        public event Action<StatusSnapshot> StatusChanged;

        public DesiredEngineState DesiredState
        {
            get
            {
                lock (_stateLock)
                {
                    return _desiredState;
                }
            }
        }

        public StopReason CurrentStopReason
        {
            get
            {
                lock (_stateLock)
                {
                    return _stopReason;
                }
            }
        }

        public bool StartedIpcOnly
        {
            get
            {
                lock (_stateLock)
                {
                    return _startedIpcOnly;
                }
            }
        }

        public int RetryAttempt
        {
            get
            {
                lock (_stateLock)
                {
                    return _retryAttempt;
                }
            }
        }

        public void Initialize(bool startedIpcOnly)
        {
            ConfigLoadResult loadResult = _configStore.LoadOrRecover();
            ScmServiceInfo selfInfo = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            bool permanentEnabled = selfInfo != null && selfInfo.IsAutoStart;

            lock (_stateLock)
            {
                _currentConfig = loadResult.Config.Clone();
                _startedIpcOnly = startedIpcOnly;
                _scmStopping = false;
                _desiredState = startedIpcOnly ? DesiredEngineState.Stopped : DesiredEngineState.Running;
                _stopReason = StopReason.None;
                _retryAttempt = 0;

                _snapshot = new StatusSnapshot();
                _snapshot.SetProtectionState(ProtectionState.Disconnected);
                _snapshot.PermanentEnabled = permanentEnabled;
                _snapshot.ActivePresetIndex = _currentConfig.PresetIndex;
                _snapshot.DnsResolver = _currentConfig.DnsResolver;
                _snapshot.CustomArgs = _currentConfig.CustomArgs;
                _snapshot.ConfigRecovered = loadResult.WasRecovered;
                _snapshot.RetryAttempt = 0;
                _snapshot.RetryMax = _options.MaxRetries;
                _snapshot.EnginePid = 0;
                _snapshot.Version = BraltiConstants.AppVersion;
                _snapshot.StoppedMidSession = false;
            }

            if (loadResult.WasRecovered)
            {
                _logBuffer.Append("[service] Corrupt config backed up and restored to defaults: " + loadResult.WarningMessage);
            }

            _logBuffer.Append(
                "[service] Initialized (startedIpcOnly=" + startedIpcOnly +
                ", permanent=" + permanentEnabled +
                ", preset=" + _currentConfig.PresetIndex + ").");

            if (startedIpcOnly)
            {
                ArmIdleWatchdog();
            }
        }

        public StatusSnapshot GetStatusSnapshot()
        {
            lock (_stateLock)
            {
                return _snapshot.Clone();
            }
        }

        public bool ShouldReleaseIdle()
        {
            lock (_stateLock)
            {
                return _startedIpcOnly && _desiredState == DesiredEngineState.Stopped;
            }
        }

        public async Task<OrchestratorResult> ConnectAsync(CancellationToken cancellationToken)
        {
            if (IsScmStoppingOrDisposed())
            {
                return OrchestratorResult.Fail(
                    BraltiErrorCode.ERR_SERVICE_UNREACHABLE,
                    0,
                    string.Empty,
                    GetStatusSnapshot());
            }

            await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (IsScmStoppingOrDisposed())
                {
                    return OrchestratorResult.Fail(
                        BraltiErrorCode.ERR_SERVICE_UNREACHABLE,
                        0,
                        string.Empty,
                        GetStatusSnapshot());
                }

                CancelIdleWatchdog();
                CancelRecoveryAndUptimeTokens();

                IEngineProcess existing;
                ProtectionState currentState;
                lock (_stateLock)
                {
                    _startedIpcOnly = false;
                    existing = _activeProcess;
                    currentState = _snapshot.GetProtectionState();
                }

                if (currentState == ProtectionState.Protected && existing != null && !existing.HasExited)
                {
                    lock (_stateLock)
                    {
                        _desiredState = DesiredEngineState.Running;
                        _stopReason = StopReason.None;
                    }

                    return OrchestratorResult.Ok(GetStatusSnapshot(), false);
                }

                if (existing != null)
                {
                    lock (_stateLock)
                    {
                        _stopReason = StopReason.Reconfigure;
                    }

                    bool stoppedOld = await StopActiveProcessUnderGateAsync(_options.IpcStopTimeoutMs).ConfigureAwait(false);
                    if (!stoppedOld)
                    {
                        StatusSnapshot stopErrSnap = TransitionToError(BraltiErrorCode.ERR_STOP_TIMEOUT, 0);
                        return OrchestratorResult.Fail(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, string.Empty, stopErrSnap);
                    }
                }

                lock (_stateLock)
                {
                    _desiredState = DesiredEngineState.Running;
                    _stopReason = StopReason.None;
                    _retryAttempt = 0;
                    _snapshot.RetryAttempt = 0;
                    _snapshot.StoppedMidSession = false;
                    _snapshot.SetErrorCode(BraltiErrorCode.None);
                    _snapshot.NativeErrorCode = 0;
                }

                TransitionState(ProtectionState.Connecting);
                CancellationToken connectToken = ResetConnectToken(cancellationToken);

                try
                {
                    return await StartEngineUnderGateAsync(false, connectToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    lock (_stateLock)
                    {
                        if (_desiredState == DesiredEngineState.Running &&
                            _stopReason == StopReason.None &&
                            !_scmStopping &&
                            _snapshot.GetProtectionState() == ProtectionState.Connecting)
                        {
                            _desiredState = DesiredEngineState.Stopped;
                            _snapshot.EnginePid = 0;
                            _snapshot.SetProtectionState(ProtectionState.Disconnected);
                        }
                    }

                    return OrchestratorResult.Ok(GetStatusSnapshot(), false);
                }
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task<OrchestratorResult> DisconnectAsync(bool selfStopIfDemandStart)
        {
            CancelConnectAndRecoveryTokens();

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                CancelIdleWatchdog();
                CancelRecoveryAndUptimeTokens();

                lock (_stateLock)
                {
                    _desiredState = DesiredEngineState.Stopped;
                    _stopReason = StopReason.UserIpc;
                    _retryAttempt = 0;
                    _snapshot.RetryAttempt = 0;
                    _snapshot.StoppedMidSession = false;
                }

                bool stopped = await StopActiveProcessUnderGateAsync(_options.IpcStopTimeoutMs).ConfigureAwait(false);
                if (!stopped)
                {
                    StatusSnapshot errSnap = TransitionToError(BraltiErrorCode.ERR_STOP_TIMEOUT, 0);
                    return OrchestratorResult.Fail(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, string.Empty, errSnap);
                }

                StatusSnapshot snap;
                bool isPermanent;
                lock (_stateLock)
                {
                    _snapshot.EnginePid = 0;
                    _snapshot.SetErrorCode(BraltiErrorCode.None);
                    _snapshot.NativeErrorCode = 0;
                    _snapshot.SetProtectionState(ProtectionState.Disconnected);
                    isPermanent = _snapshot.PermanentEnabled;
                    snap = _snapshot.Clone();
                }

                _logBuffer.Append("[service] Disconnected by user request.");
                PublishStatusChanged(snap);

                bool shouldSelfStop = selfStopIfDemandStart && !isPermanent;
                if (shouldSelfStop)
                {
                    InvokeSelfStopRequested();
                }

                return OrchestratorResult.Ok(snap, shouldSelfStop);
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task<OrchestratorResult> CancelRecoveryAsync()
        {
            CancelConnectAndRecoveryTokens();

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                CancelRecoveryAndUptimeTokens();

                lock (_stateLock)
                {
                    _desiredState = DesiredEngineState.Stopped;
                    _stopReason = StopReason.UserIpc;
                    _retryAttempt = 0;
                    _snapshot.RetryAttempt = 0;
                    _snapshot.StoppedMidSession = false;
                }

                bool stopped = await StopActiveProcessUnderGateAsync(_options.IpcStopTimeoutMs).ConfigureAwait(false);
                if (!stopped)
                {
                    StatusSnapshot errSnap = TransitionToError(BraltiErrorCode.ERR_STOP_TIMEOUT, 0);
                    return OrchestratorResult.Fail(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, string.Empty, errSnap);
                }

                StatusSnapshot snap;
                lock (_stateLock)
                {
                    _snapshot.EnginePid = 0;
                    _snapshot.SetErrorCode(BraltiErrorCode.None);
                    _snapshot.NativeErrorCode = 0;
                    _snapshot.SetProtectionState(ProtectionState.Disconnected);
                    snap = _snapshot.Clone();
                }

                _logBuffer.Append("[service] Recovery cancelled by user.");
                PublishStatusChanged(snap);
                return OrchestratorResult.Ok(snap, false);
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task<OrchestratorResult> UpdateConfigAsync(
            int presetIndex,
            string dnsResolver,
            string customArgs,
            bool applyIfRunning)
        {
            if (!PresetCatalog.IsValidPresetIndex(presetIndex))
            {
                return OrchestratorResult.Fail(
                    BraltiErrorCode.ERR_INVALID_ARGS,
                    0,
                    ArgumentValidator.ValInvalidArgs,
                    GetStatusSnapshot());
            }

            string normalizedDns = PresetCatalog.NormalizeDnsResolverName(dnsResolver);
            string normalizedCustomArgs = customArgs == null ? string.Empty : customArgs.Trim();

            if (presetIndex == PresetCatalog.CustomPresetIndex)
            {
                ArgumentValidationResult validation = ArgumentValidator.Validate(normalizedCustomArgs);
                if (!validation.IsValid)
                {
                    return OrchestratorResult.Fail(
                        BraltiErrorCode.ERR_INVALID_ARGS,
                        0,
                        validation.ValidationKey,
                        GetStatusSnapshot());
                }

                normalizedCustomArgs = validation.NormalizedArguments;
            }

            // If restarting an active connection, preempt any pending connect/recovery first.
            bool shouldPreempt = false;
            lock (_stateLock)
            {
                shouldPreempt = applyIfRunning && _desiredState == DesiredEngineState.Running;
            }

            if (shouldPreempt)
            {
                CancelConnectAndRecoveryTokens();
            }

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                ServiceConfig updated = new ServiceConfig();
                updated.SchemaVersion = ServiceConfig.CurrentSchemaVersion;
                updated.PresetIndex = presetIndex;
                updated.DnsResolver = normalizedDns;
                updated.CustomArgs = normalizedCustomArgs;

                _configStore.Save(updated);

                bool restartEngine;
                StatusSnapshot snap;
                lock (_stateLock)
                {
                    _currentConfig = updated.Clone();
                    _snapshot.ActivePresetIndex = updated.PresetIndex;
                    _snapshot.DnsResolver = updated.DnsResolver;
                    _snapshot.CustomArgs = updated.CustomArgs;
                    _snapshot.ConfigRecovered = false;
                    restartEngine = applyIfRunning && _desiredState == DesiredEngineState.Running && !_scmStopping;
                    snap = _snapshot.Clone();
                }

                _logBuffer.Append(
                    "[service] Configuration updated (preset=" + updated.PresetIndex +
                    ", dns=" + updated.DnsResolver +
                    ", applyIfRunning=" + applyIfRunning + ").");

                if (!restartEngine)
                {
                    // G1-ACT-7: Never auto-start engine when Disconnected or Error.
                    PublishStatusChanged(snap);
                    return OrchestratorResult.Ok(snap, false);
                }

                CancelRecoveryAndUptimeTokens();

                lock (_stateLock)
                {
                    _stopReason = StopReason.Reconfigure;
                    _retryAttempt = 0;
                    _snapshot.RetryAttempt = 0;
                    _snapshot.SetErrorCode(BraltiErrorCode.None);
                    _snapshot.NativeErrorCode = 0;
                }

                bool stopped = await StopActiveProcessUnderGateAsync(_options.IpcStopTimeoutMs).ConfigureAwait(false);
                if (!stopped)
                {
                    StatusSnapshot stopErrSnap = TransitionToError(BraltiErrorCode.ERR_STOP_TIMEOUT, 0);
                    return OrchestratorResult.Fail(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, string.Empty, stopErrSnap);
                }

                lock (_stateLock)
                {
                    _desiredState = DesiredEngineState.Running;
                    _stopReason = StopReason.None;
                }

                TransitionState(ProtectionState.Connecting);
                CancellationToken connectToken = ResetConnectToken(CancellationToken.None);

                try
                {
                    return await StartEngineUnderGateAsync(false, connectToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    lock (_stateLock)
                    {
                        if (_desiredState == DesiredEngineState.Running &&
                            _stopReason == StopReason.None &&
                            !_scmStopping &&
                            _snapshot.GetProtectionState() == ProtectionState.Connecting)
                        {
                            _desiredState = DesiredEngineState.Stopped;
                            _snapshot.EnginePid = 0;
                            _snapshot.SetProtectionState(ProtectionState.Disconnected);
                        }
                    }

                    return OrchestratorResult.Ok(GetStatusSnapshot(), false);
                }
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task<OrchestratorResult> SetPermanentModeAsync(bool permanentEnabled)
        {
            if (!permanentEnabled)
            {
                CancelConnectAndRecoveryTokens();
            }

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                int win32Error;
                if (!_scmSelfConfigurator.ConfigurePermanentMode(permanentEnabled, out win32Error))
                {
                    BraltiErrorCode mappedErr = ErrorCodeMapper.FromWin32Error(win32Error);
                    _logBuffer.Append("[service] SCM ConfigurePermanentMode(" + permanentEnabled + ") failed: Win32 " + win32Error);
                    return OrchestratorResult.Fail(mappedErr, win32Error, string.Empty, GetStatusSnapshot());
                }

                if (permanentEnabled)
                {
                    CancelIdleWatchdog();

                    bool alreadyRunning;
                    IEngineProcess existing;
                    StatusSnapshot snap;
                    lock (_stateLock)
                    {
                        _startedIpcOnly = false;
                        _snapshot.PermanentEnabled = true;
                        existing = _activeProcess;
                        alreadyRunning = _desiredState == DesiredEngineState.Running &&
                                         _snapshot.GetProtectionState() == ProtectionState.Protected &&
                                         existing != null &&
                                         !existing.HasExited;
                        snap = _snapshot.Clone();
                    }

                    _logBuffer.Append("[service] Permanent Service enabled (AutoStart + BFE/Tcpip).");

                    if (alreadyRunning)
                    {
                        PublishStatusChanged(snap);
                        return OrchestratorResult.Ok(snap, false);
                    }

                    CancelRecoveryAndUptimeTokens();

                    lock (_stateLock)
                    {
                        _desiredState = DesiredEngineState.Running;
                        _stopReason = StopReason.None;
                        _retryAttempt = 0;
                        _snapshot.RetryAttempt = 0;
                        _snapshot.StoppedMidSession = false;
                        _snapshot.SetErrorCode(BraltiErrorCode.None);
                        _snapshot.NativeErrorCode = 0;
                    }

                    TransitionState(ProtectionState.Connecting);
                    CancellationToken connectToken = ResetConnectToken(CancellationToken.None);

                    try
                    {
                        return await StartEngineUnderGateAsync(false, connectToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return OrchestratorResult.Ok(GetStatusSnapshot(), false);
                    }
                }
                else
                {
                    // FR-10: Switch to DemandStart, unconditionally stop engine, then self-stop service.
                    CancelIdleWatchdog();
                    CancelRecoveryAndUptimeTokens();

                    lock (_stateLock)
                    {
                        _snapshot.PermanentEnabled = false;
                        _desiredState = DesiredEngineState.Stopped;
                        _stopReason = StopReason.UserIpc;
                        _retryAttempt = 0;
                        _snapshot.RetryAttempt = 0;
                        _snapshot.StoppedMidSession = false;
                    }

                    bool stopped = await StopActiveProcessUnderGateAsync(_options.ScmStopTimeoutMs).ConfigureAwait(false);
                    if (!stopped)
                    {
                        StatusSnapshot stopErrSnap = TransitionToError(BraltiErrorCode.ERR_STOP_TIMEOUT, 0);
                        return OrchestratorResult.Fail(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, string.Empty, stopErrSnap);
                    }

                    StatusSnapshot snap;
                    lock (_stateLock)
                    {
                        _snapshot.EnginePid = 0;
                        _snapshot.SetErrorCode(BraltiErrorCode.None);
                        _snapshot.NativeErrorCode = 0;
                        _snapshot.SetProtectionState(ProtectionState.Disconnected);
                        snap = _snapshot.Clone();
                    }

                    _logBuffer.Append("[service] Permanent Service disabled (DemandStart); stopping service.");
                    PublishStatusChanged(snap);
                    InvokeSelfStopRequested();
                    return OrchestratorResult.Ok(snap, true);
                }
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task<bool> ReleaseIdleAsync()
        {
            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!ShouldReleaseIdle())
                {
                    return false;
                }

                CancelIdleWatchdog();
                _logBuffer.Append("[service] ReleaseIdle accepted while startedIpcOnly && DesiredState == Stopped.");
                InvokeSelfStopRequested();
                return true;
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task OnScmStopAsync()
        {
            lock (_stateLock)
            {
                _scmStopping = true;
            }

            CancelIdleWatchdog();
            CancelConnectAndRecoveryTokens();

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                CancelRecoveryAndUptimeTokens();

                bool wasRunning;
                lock (_stateLock)
                {
                    ProtectionState st = _snapshot.GetProtectionState();
                    wasRunning = _desiredState == DesiredEngineState.Running ||
                                 st == ProtectionState.Protected ||
                                 st == ProtectionState.Connecting ||
                                 st == ProtectionState.Reconnecting;

                    _desiredState = DesiredEngineState.Stopped;
                    _stopReason = StopReason.ScmStop;
                    _retryAttempt = 0;
                    _snapshot.RetryAttempt = 0;
                    _snapshot.StoppedMidSession = wasRunning;
                }

                _logBuffer.Append("[service] External SCM Stop received (StopReason=ScmStop).");

                bool stopped = await StopActiveProcessUnderGateAsync(_options.ScmStopTimeoutMs).ConfigureAwait(false);

                StatusSnapshot snap;
                lock (_stateLock)
                {
                    _snapshot.EnginePid = 0;
                    if (stopped)
                    {
                        _snapshot.SetErrorCode(BraltiErrorCode.None);
                        _snapshot.NativeErrorCode = 0;
                        _snapshot.SetProtectionState(ProtectionState.Disconnected);
                    }
                    else
                    {
                        _snapshot.SetErrorCode(BraltiErrorCode.ERR_STOP_TIMEOUT);
                        _snapshot.NativeErrorCode = 0;
                        _snapshot.SetProtectionState(ProtectionState.Error);
                    }

                    snap = _snapshot.Clone();
                }

                PublishStatusChanged(snap);
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public LogBatch GetLogs(long sinceSequence)
        {
            return _logBuffer.GetSince(sinceSequence);
        }

        public void ClearLogs()
        {
            _logBuffer.Clear();
        }

        public void Dispose()
        {
            lock (_stateLock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _scmStopping = true;
            }

            CancelIdleWatchdog();
            CancelConnectAndRecoveryTokens();

            IEngineProcess proc = null;
            lock (_stateLock)
            {
                proc = _activeProcess;
                _activeProcess = null;
            }

            if (proc != null)
            {
                try
                {
                    proc.ForceTerminate();
                    proc.WaitForExit(1000);
                    proc.Dispose();
                }
                catch
                {
                }
            }

            _commandGate.Dispose();
        }

        private async Task<OrchestratorResult> StartEngineUnderGateAsync(
            bool isReconnectAttempt,
            CancellationToken connectToken)
        {
            string resolvedArgs;
            lock (_stateLock)
            {
                resolvedArgs = PresetCatalog.ResolveArguments(_currentConfig);
            }

            ReadinessResult result = await _readinessVerifier.VerifyAndStartAsync(
                resolvedArgs,
                0,
                connectToken).ConfigureAwait(false);

            if (result.Success)
            {
                IEngineProcess proc = result.Process;
                long epoch;

                lock (_stateLock)
                {
                    if (_desiredState != DesiredEngineState.Running || _stopReason != StopReason.None || _scmStopping)
                    {
                        // Preempted just as readiness finished.
                        proc.ForceTerminate();
                        proc.WaitForExit(1000);
                        proc.Dispose();
                        return OrchestratorResult.Ok(_snapshot.Clone(), false);
                    }

                    _activeProcess = proc;
                    _usedFallbackVerification = result.UsedFallbackVerification;
                    _protectedAtUtc = _options.UtcNowProvider();
                    _lastRunningErrorCode = BraltiErrorCode.None;
                    _lastRunningNativeCode = 0;
                    _protectedEpoch++;
                    epoch = _protectedEpoch;

                    _snapshot.EnginePid = proc.ProcessId;
                    _snapshot.SetErrorCode(BraltiErrorCode.None);
                    _snapshot.NativeErrorCode = 0;
                    _snapshot.StoppedMidSession = false;
                    _snapshot.SetProtectionState(ProtectionState.Protected);
                }

                AttachActiveProcessHandlers(proc);
                ArmUptimeResetTimer(epoch);

                StatusSnapshot protectedSnap = GetStatusSnapshot();
                PublishStatusChanged(protectedSnap);
                return OrchestratorResult.Ok(protectedSnap, false);
            }

            // Startup failed
            lock (_stateLock)
            {
                _snapshot.EnginePid = 0;
            }

            if (!isReconnectAttempt || ErrorCodeMapper.IsFatalNonRecoverable(result.ErrorCode))
            {
                StatusSnapshot errSnap = TransitionToError(result.ErrorCode, result.NativeErrorCode);
                return OrchestratorResult.Fail(result.ErrorCode, result.NativeErrorCode, string.Empty, errSnap);
            }

            // Transient failure during reconnect attempt -> schedule next retry or exhaust
            ScheduleNextRetryOrExhaustUnderGate(result.ErrorCode, result.NativeErrorCode);
            StatusSnapshot afterRetrySnap = GetStatusSnapshot();
            if (afterRetrySnap.GetProtectionState() == ProtectionState.Error)
            {
                return OrchestratorResult.Fail(
                    afterRetrySnap.GetErrorCode(),
                    afterRetrySnap.NativeErrorCode,
                    string.Empty,
                    afterRetrySnap);
            }

            return OrchestratorResult.Ok(afterRetrySnap, false);
        }

        private void AttachActiveProcessHandlers(IEngineProcess proc)
        {
            int trackedPid = proc.ProcessId;

            proc.OutputLineReceived += delegate(string line)
            {
                _logBuffer.Append("[engine] " + line);

                BraltiErrorCode errCode;
                int nativeCode;
                if (ErrorCodeMapper.TryParseEngineErrorLine(line, out errCode, out nativeCode))
                {
                    lock (_stateLock)
                    {
                        if (_activeProcess == proc && _lastRunningErrorCode == BraltiErrorCode.None)
                        {
                            _lastRunningErrorCode = errCode;
                            _lastRunningNativeCode = nativeCode;
                        }
                    }
                }
            };

            proc.Exited += delegate(int exitCode)
            {
                Task.Run(delegate()
                {
                    return HandleUnexpectedProcessExitAsync(proc, trackedPid, exitCode);
                });
            };

            if (proc.HasExited)
            {
                int exitCode = proc.ExitCode;
                Task.Run(delegate()
                {
                    return HandleUnexpectedProcessExitAsync(proc, trackedPid, exitCode);
                });
            }
        }

        private async Task HandleUnexpectedProcessExitAsync(
            IEngineProcess exitedProcess,
            int trackedPid,
            int exitCode)
        {
            if (IsScmStoppingOrDisposed())
            {
                return;
            }

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                bool shouldHandle;
                bool withinFallbackWindow;
                BraltiErrorCode detectedErr;
                int detectedNative;

                lock (_stateLock)
                {
                    if (_activeProcess == null ||
                        !object.ReferenceEquals(_activeProcess, exitedProcess) ||
                        _activeProcess.ProcessId != trackedPid)
                    {
                        return;
                    }

                    _activeProcess = null;
                    _snapshot.EnginePid = 0;
                    _protectedEpoch++;

                    shouldHandle = _desiredState == DesiredEngineState.Running &&
                                   _stopReason == StopReason.None &&
                                   !_scmStopping;

                    double elapsedMs = (_options.UtcNowProvider() - _protectedAtUtc).TotalMilliseconds;
                    withinFallbackWindow = _usedFallbackVerification &&
                                           elapsedMs < _options.InitialStabilityWindowMs;

                    detectedErr = _lastRunningErrorCode;
                    detectedNative = _lastRunningNativeCode;
                }

                CancelUptimeToken();

                try
                {
                    exitedProcess.Dispose();
                }
                catch
                {
                }

                if (!shouldHandle)
                {
                    return;
                }

                if (detectedErr == BraltiErrorCode.None && IsExplicitWin32DriverError(exitCode))
                {
                    detectedErr = ErrorCodeMapper.FromWin32Error(exitCode);
                    detectedNative = exitCode;
                }

                _logBuffer.Append(
                    "[service] Engine exited unexpectedly (PID " + trackedPid +
                    ", exitCode=" + exitCode +
                    ", detectedError=" + detectedErr + ").");

                if (withinFallbackWindow)
                {
                    BraltiErrorCode startupErr = detectedErr != BraltiErrorCode.None
                        ? detectedErr
                        : BraltiErrorCode.ERR_UNKNOWN;
                    int startupNative = detectedErr != BraltiErrorCode.None ? detectedNative : exitCode;
                    _logBuffer.Append("[service] Early exit during fallback stability window; surfacing startup error.");
                    TransitionToError(startupErr, startupNative);
                    return;
                }

                if (detectedErr != BraltiErrorCode.None && ErrorCodeMapper.IsFatalNonRecoverable(detectedErr))
                {
                    _logBuffer.Append("[service] Fatal non-recoverable error (" + detectedErr + "); skipping auto-recovery.");
                    TransitionToError(detectedErr, detectedNative);
                    return;
                }

                ScheduleNextRetryOrExhaustUnderGate(detectedErr, detectedNative != 0 ? detectedNative : exitCode);
            }
            finally
            {
                _commandGate.Release();
            }
        }

        private void ScheduleNextRetryOrExhaustUnderGate(BraltiErrorCode lastError, int lastNativeCode)
        {
            bool exhausted = _retryAttempt >= _options.MaxRetries;
            if (exhausted)
            {
                _logBuffer.Append("[service] Auto-recovery exhausted after " + _options.MaxRetries + " attempts.");
                TransitionToError(BraltiErrorCode.ERR_RECOVERY_EXHAUSTED, lastNativeCode);
                return;
            }

            _retryAttempt++;
            int attempt = _retryAttempt;
            int[] delays = _options.BackoffDelaysMs;
            int delayMs = (delays != null && delays.Length > 0)
                ? delays[Math.Min(attempt - 1, delays.Length - 1)]
                : 1000;

            CancellationToken recoveryToken;
            long generation;
            StatusSnapshot snap;

            lock (_ctsLock)
            {
                DisposeCts(ref _recoveryCts);
                _recoveryCts = new CancellationTokenSource();
                _recoveryGeneration++;
                generation = _recoveryGeneration;
                recoveryToken = _recoveryCts.Token;
            }

            lock (_stateLock)
            {
                _snapshot.EnginePid = 0;
                _snapshot.RetryAttempt = attempt;
                _snapshot.RetryMax = _options.MaxRetries;
                _snapshot.SetErrorCode(lastError);
                _snapshot.NativeErrorCode = lastNativeCode;
                _snapshot.SetProtectionState(ProtectionState.Reconnecting);
                snap = _snapshot.Clone();
            }

            _logBuffer.Append(
                "[service] Scheduling recovery attempt " + attempt + "/" + _options.MaxRetries +
                " in " + delayMs + " ms.");
            PublishStatusChanged(snap);

            Task.Run(delegate()
            {
                return RunRecoveryAttemptAsync(generation, delayMs, recoveryToken);
            });
        }

        private async Task RunRecoveryAttemptAsync(long generation, int delayMs, CancellationToken token)
        {
            try
            {
                await _options.DelayProvider(delayMs, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                return;
            }

            if (token.IsCancellationRequested || IsScmStoppingOrDisposed())
            {
                return;
            }

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (token.IsCancellationRequested || IsScmStoppingOrDisposed())
                {
                    return;
                }

                lock (_ctsLock)
                {
                    if (generation != _recoveryGeneration)
                    {
                        return;
                    }
                }

                lock (_stateLock)
                {
                    if (_desiredState != DesiredEngineState.Running || _stopReason != StopReason.None)
                    {
                        return;
                    }
                }

                TransitionState(ProtectionState.Connecting);
                CancellationToken connectToken = ResetConnectToken(token);

                try
                {
                    await StartEngineUnderGateAsync(true, connectToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
            finally
            {
                _commandGate.Release();
            }
        }

        private async Task<bool> StopActiveProcessUnderGateAsync(int stopTimeoutMs)
        {
            IEngineProcess procToStop;
            lock (_stateLock)
            {
                procToStop = _activeProcess;
                _activeProcess = null;
                _protectedEpoch++;
            }

            if (procToStop == null)
            {
                return true;
            }

            if (!procToStop.HasExited)
            {
                TransitionState(ProtectionState.Disconnecting);
            }

            bool exited = await Task.Run(delegate()
            {
                return StopProcessSynchronously(procToStop, stopTimeoutMs);
            }).ConfigureAwait(false);

            lock (_stateLock)
            {
                _snapshot.EnginePid = 0;
            }

            return exited;
        }

        private bool StopProcessSynchronously(IEngineProcess proc, int stopTimeoutMs)
        {
            try
            {
                if (proc.HasExited)
                {
                    return true;
                }

                Stopwatch sw = Stopwatch.StartNew();
                bool ctrlCSent = proc.SendCtrlC();
                if (ctrlCSent)
                {
                    int ctrlWait = Math.Min(_options.GracefulCtrlCWaitMs, Math.Max(100, stopTimeoutMs));
                    if (proc.WaitForExit(ctrlWait))
                    {
                        return true;
                    }
                }

                proc.ForceTerminate();
                int remaining = Math.Max(250, stopTimeoutMs - (int)sw.ElapsedMilliseconds);
                return proc.WaitForExit(remaining);
            }
            finally
            {
                try
                {
                    proc.Dispose();
                }
                catch
                {
                }
            }
        }

        private void ArmUptimeResetTimer(long sessionEpoch)
        {
            CancellationToken token;
            lock (_ctsLock)
            {
                DisposeCts(ref _uptimeCts);
                _uptimeCts = new CancellationTokenSource();
                token = _uptimeCts.Token;
            }

            Task.Run(delegate()
            {
                return RunUptimeResetAsync(sessionEpoch, token);
            });
        }

        private async Task RunUptimeResetAsync(long sessionEpoch, CancellationToken token)
        {
            try
            {
                await _options.DelayProvider(_options.UptimeResetDelayMs, token).ConfigureAwait(false);
            }
            catch
            {
                return;
            }

            if (token.IsCancellationRequested || IsScmStoppingOrDisposed())
            {
                return;
            }

            StatusSnapshot changedSnap = null;
            lock (_stateLock)
            {
                if (_protectedEpoch == sessionEpoch &&
                    _snapshot.GetProtectionState() == ProtectionState.Protected &&
                    _retryAttempt != 0)
                {
                    _retryAttempt = 0;
                    _snapshot.RetryAttempt = 0;
                    changedSnap = _snapshot.Clone();
                }
            }

            if (changedSnap != null)
            {
                _logBuffer.Append("[service] 60s continuous uptime reached; recovery retry counter reset to 0.");
                PublishStatusChanged(changedSnap);
            }
        }

        private void ArmIdleWatchdog()
        {
            CancellationToken token;
            lock (_ctsLock)
            {
                DisposeCts(ref _watchdogCts);
                _watchdogCts = new CancellationTokenSource();
                token = _watchdogCts.Token;
            }

            Task.Run(delegate()
            {
                return RunIdleWatchdogAsync(token);
            });
        }

        private async Task RunIdleWatchdogAsync(CancellationToken token)
        {
            try
            {
                await _options.DelayProvider(_options.IdleWatchdogTimeoutMs, token).ConfigureAwait(false);
            }
            catch
            {
                return;
            }

            if (token.IsCancellationRequested || IsScmStoppingOrDisposed())
            {
                return;
            }

            await _commandGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (token.IsCancellationRequested || IsScmStoppingOrDisposed())
                {
                    return;
                }

                if (ShouldReleaseIdle())
                {
                    _logBuffer.Append("[service] Idle-stop watchdog elapsed while startedIpcOnly && DesiredState == Stopped; releasing service.");
                    InvokeSelfStopRequested();
                }
            }
            finally
            {
                _commandGate.Release();
            }
        }

        private StatusSnapshot TransitionToError(BraltiErrorCode errorCode, int nativeErrorCode)
        {
            StatusSnapshot snap;
            lock (_stateLock)
            {
                _desiredState = DesiredEngineState.Stopped;
                _snapshot.EnginePid = 0;
                _snapshot.SetErrorCode(errorCode);
                _snapshot.NativeErrorCode = nativeErrorCode;
                _snapshot.SetProtectionState(ProtectionState.Error);
                snap = _snapshot.Clone();
            }

            PublishStatusChanged(snap);
            return snap;
        }

        private void TransitionState(ProtectionState newState)
        {
            StatusSnapshot snap;
            lock (_stateLock)
            {
                _snapshot.SetProtectionState(newState);
                snap = _snapshot.Clone();
            }

            PublishStatusChanged(snap);
        }

        private void PublishStatusChanged(StatusSnapshot snapshot)
        {
            Action<StatusSnapshot> handler = StatusChanged;
            if (handler != null)
            {
                handler(snapshot);
            }
        }

        private void InvokeSelfStopRequested()
        {
            Action callback = _options.OnSelfStopRequested;
            if (callback != null)
            {
                callback();
            }
        }

        private CancellationToken ResetConnectToken(CancellationToken externalToken)
        {
            lock (_ctsLock)
            {
                DisposeCts(ref _connectCts);
                _connectCts = externalToken.CanBeCanceled
                    ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
                    : new CancellationTokenSource();
                return _connectCts.Token;
            }
        }

        private void CancelConnectAndRecoveryTokens()
        {
            lock (_ctsLock)
            {
                _recoveryGeneration++;
                DisposeCts(ref _connectCts);
                DisposeCts(ref _recoveryCts);
                DisposeCts(ref _uptimeCts);
            }
        }

        private void CancelRecoveryAndUptimeTokens()
        {
            lock (_ctsLock)
            {
                _recoveryGeneration++;
                DisposeCts(ref _recoveryCts);
                DisposeCts(ref _uptimeCts);
            }
        }

        private void CancelUptimeToken()
        {
            lock (_ctsLock)
            {
                DisposeCts(ref _uptimeCts);
            }
        }

        private void CancelIdleWatchdog()
        {
            lock (_ctsLock)
            {
                DisposeCts(ref _watchdogCts);
            }
        }

        private static void DisposeCts(ref CancellationTokenSource cts)
        {
            CancellationTokenSource local = cts;
            cts = null;
            if (local != null)
            {
                try
                {
                    local.Cancel();
                }
                catch
                {
                }

                try
                {
                    local.Dispose();
                }
                catch
                {
                }
            }
        }

        private bool IsScmStoppingOrDisposed()
        {
            lock (_stateLock)
            {
                return _scmStopping || _disposed;
            }
        }

        private static bool IsExplicitWin32DriverError(int code)
        {
            return code == 2 ||
                   code == 577 ||
                   code == 654 ||
                   code == 1072 ||
                   code == 1275 ||
                   code == 1753;
        }
    }
}
