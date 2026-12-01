using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using BraltiDNS.Core;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Presets;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Core.Validation;
using BraltiDNS.UI.Localization;

namespace BraltiDNS.UI.Services
{
    public sealed class AppUiState
    {
        public AppUiState()
        {
            ProtectionState = ProtectionState.Disconnected;
            DnsResolver = DnsResolverChoice.Yandex;
            CustomArgs = string.Empty;
            ActiveErrorCode = BraltiErrorCode.None;
            SettingsErrorCode = BraltiErrorCode.None;
            RetryMax = 3;
            Version = BraltiConstants.AppVersion;
            Language = UiPreferences.LanguageEnglish;
        }

        public ProtectionState ProtectionState { get; set; }
        public bool PermanentServiceEnabled { get; set; }
        public bool StartWithWindowsEnabled { get; set; }
        public int ActivePresetIndex { get; set; }
        public DnsResolverChoice DnsResolver { get; set; }
        public string CustomArgs { get; set; }
        public BraltiErrorCode ActiveErrorCode { get; set; }
        public int NativeErrorCode { get; set; }
        public bool StoppedMidSession { get; set; }
        public BraltiErrorCode SettingsErrorCode { get; set; }
        public int SettingsNativeErrorCode { get; set; }
        public int RetryAttempt { get; set; }
        public int RetryMax { get; set; }
        public bool ConfigRecovered { get; set; }
        public bool IsServiceBusy { get; set; }
        public bool IsStartupBusy { get; set; }
        public bool AdvancedExpanded { get; set; }
        public bool HasShownTrayNotice { get; set; }
        public string Language { get; set; }
        public string Version { get; set; }

        public AppUiState Clone()
        {
            AppUiState copy = new AppUiState();
            copy.ProtectionState = ProtectionState;
            copy.PermanentServiceEnabled = PermanentServiceEnabled;
            copy.StartWithWindowsEnabled = StartWithWindowsEnabled;
            copy.ActivePresetIndex = ActivePresetIndex;
            copy.DnsResolver = DnsResolver;
            copy.CustomArgs = CustomArgs ?? string.Empty;
            copy.ActiveErrorCode = ActiveErrorCode;
            copy.NativeErrorCode = NativeErrorCode;
            copy.StoppedMidSession = StoppedMidSession;
            copy.SettingsErrorCode = SettingsErrorCode;
            copy.SettingsNativeErrorCode = SettingsNativeErrorCode;
            copy.RetryAttempt = RetryAttempt;
            copy.RetryMax = RetryMax;
            copy.ConfigRecovered = ConfigRecovered;
            copy.IsServiceBusy = IsServiceBusy;
            copy.IsStartupBusy = IsStartupBusy;
            copy.AdvancedExpanded = AdvancedExpanded;
            copy.HasShownTrayNotice = HasShownTrayNotice;
            copy.Language = Language ?? UiPreferences.LanguageEnglish;
            copy.Version = Version ?? BraltiConstants.AppVersion;
            return copy;
        }
    }

    public sealed class LogViewSnapshot
    {
        public LogViewSnapshot(IList<string> lines, int totalCount)
        {
            Lines = lines ?? new List<string>();
            TotalCount = totalCount;
        }

        public IList<string> Lines { get; private set; }
        public int TotalCount { get; private set; }
    }

    public sealed class AppStateController : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private readonly LocalizationService _localization;
        private readonly UiPrefsStore _uiPrefsStore;
        private readonly ServiceConfigStore _configStore;
        private readonly StartupRegistryManager _startupManager;
        private readonly IScmClient _scmClient;
        private readonly IpcClient _ipcClient;
        private readonly ServiceWatcher _serviceWatcher;
        private readonly string _executablePath;
        private readonly bool _enableServiceWatcher;
        private readonly SemaphoreSlim _commandGate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        private readonly object _stateLock = new object();
        private readonly List<string> _logLines = new List<string>();

        private enum FailedSettingsOperation
        {
            None = 0,
            StartupToggle = 1,
            PermanentToggle = 2,
            PresetOrDns = 3,
            CustomArgs = 4
        }

        private AppUiState _state = new AppUiState();
        private UiPreferences _prefs;
        private long _latestLogSequence;
        private int _totalLogLines;
        private bool _initialized;
        private bool _disposed;
        private FailedSettingsOperation _failedSettingsOp = FailedSettingsOperation.None;
        private bool _failedStartupEnabled;
        private bool _failedPermanentEnabled;
        private int _failedPresetIndex;
        private DnsResolverChoice _failedDnsResolver = DnsResolverChoice.Yandex;
        private string _failedCustomArgs = string.Empty;

        public AppStateController(Dispatcher dispatcher)
            : this(
                dispatcher,
                CreateInitialLocalization(new UiPrefsStore()),
                new UiPrefsStore(),
                new ServiceConfigStore(),
                new StartupRegistryManager(),
                new Win32ScmClient(),
                ResolveDefaultExecutablePath(),
                true)
        {
        }

        public AppStateController(
            Dispatcher dispatcher,
            LocalizationService localization,
            UiPrefsStore uiPrefsStore,
            ServiceConfigStore configStore,
            StartupRegistryManager startupManager,
            IScmClient scmClient,
            string executablePath,
            bool enableServiceWatcher)
        {
            if (dispatcher == null)
            {
                throw new ArgumentNullException("dispatcher");
            }

            if (localization == null)
            {
                throw new ArgumentNullException("localization");
            }

            if (uiPrefsStore == null)
            {
                throw new ArgumentNullException("uiPrefsStore");
            }

            if (configStore == null)
            {
                throw new ArgumentNullException("configStore");
            }

            if (startupManager == null)
            {
                throw new ArgumentNullException("startupManager");
            }

            if (scmClient == null)
            {
                throw new ArgumentNullException("scmClient");
            }

            _dispatcher = dispatcher;
            _localization = localization;
            _uiPrefsStore = uiPrefsStore;
            _configStore = configStore;
            _startupManager = startupManager;
            _scmClient = scmClient;
            _executablePath = string.IsNullOrWhiteSpace(executablePath)
                ? ResolveDefaultExecutablePath()
                : executablePath;
            _enableServiceWatcher = enableServiceWatcher;

            _ipcClient = new IpcClient(_scmClient, _configStore);
            _serviceWatcher = new ServiceWatcher(_scmClient);
            _serviceWatcher.ServiceChanged += OnServiceWatcherChanged;

            _prefs = _uiPrefsStore.Load();
            _localization.SetLanguage(_prefs.Language);
            _state.Language = _localization.CurrentLanguage;
            _state.AdvancedExpanded = _prefs.AdvancedExpanded;
            _state.HasShownTrayNotice = _prefs.HasShownTrayNotice;
            _state.StartWithWindowsEnabled = ReadStartupEnabledSafe();
        }

        public event EventHandler<AppUiState> StateChanged;
        public event EventHandler<LogViewSnapshot> LogsUpdated;

        public LocalizationService Localization
        {
            get { return _localization; }
        }

        public AppUiState CurrentState
        {
            get
            {
                lock (_stateLock)
                {
                    return _state.Clone();
                }
            }
        }

        public LogViewSnapshot CurrentLogs
        {
            get
            {
                lock (_stateLock)
                {
                    return new LogViewSnapshot(new List<string>(_logLines), _totalLogLines);
                }
            }
        }

        public async Task InitializeAsync()
        {
            if (_disposed || _initialized)
            {
                return;
            }

            _initialized = true;

            await _commandGate.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            bool shouldAutoConnect = false;
            try
            {
                RefreshStartupEnabledFlag();

                IpcOperationResult<StatusSnapshot> statusResult =
                    await _ipcClient.GetStatusOrReadStoppedConfigAsync(_lifetimeCts.Token).ConfigureAwait(false);

                if (statusResult.Status != null)
                {
                    ApplySnapshot(statusResult.Status);
                }

                if (!statusResult.Success)
                {
                    if (statusResult.ErrorCode == BraltiErrorCode.ERR_SERVICE_UNREACHABLE ||
                        statusResult.ErrorCode == BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE)
                    {
                        SetHomeError(statusResult.ErrorCode, statusResult.NativeErrorCode, false);
                    }
                }
                else if (statusResult.Status != null)
                {
                    ScmServiceInfo scmInfo = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    if (scmInfo.IsRunning && scmInfo.ProcessId != 0)
                    {
                        StartPipeSubscription(scmInfo.ProcessId);
                    }

                    // TBD-2 / G1-ACT-5: On launch, if Permanent Service is OFF and Disconnected, auto-connect cleanly.
                    // If Permanent Service is ON and already Protected/Running, attach without restarting.
                    if (!statusResult.Status.PermanentEnabled &&
                        statusResult.Status.GetProtectionState() == ProtectionState.Disconnected)
                    {
                        shouldAutoConnect = true;
                    }
                }

                RaiseStateChanged();

                if (_enableServiceWatcher)
                {
                    _serviceWatcher.Start();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Win32Exception ex)
            {
                BraltiErrorCode mapped = ex.NativeErrorCode == 1223
                    ? BraltiErrorCode.ERR_UAC_DENIED
                    : BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                SetHomeError(mapped, ex.NativeErrorCode, false);
                RaiseStateChanged();
            }
            catch
            {
                SetHomeError(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, 0, false);
                RaiseStateChanged();
            }
            finally
            {
                _commandGate.Release();
            }

            if (shouldAutoConnect && !_lifetimeCts.IsCancellationRequested)
            {
                await ConnectAsync().ConfigureAwait(false);
            }
        }

        public async Task ConnectAsync()
        {
            if (_disposed)
            {
                return;
            }

            await _commandGate.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            try
            {
                lock (_stateLock)
                {
                    if (_state.ProtectionState == ProtectionState.Connecting ||
                        _state.ProtectionState == ProtectionState.Disconnecting ||
                        _state.ProtectionState == ProtectionState.Protected)
                    {
                        return;
                    }

                    _state.ProtectionState = ProtectionState.Connecting;
                    _state.ActiveErrorCode = BraltiErrorCode.None;
                    _state.NativeErrorCode = 0;
                    _state.StoppedMidSession = false;
                    _state.RetryAttempt = 0;
                }

                RaiseStateChanged();

                IpcOperationResult<StatusSnapshot> res =
                    await _ipcClient.ConnectAsync(_lifetimeCts.Token).ConfigureAwait(false);

                if (res.Status != null)
                {
                    ApplySnapshot(res.Status);
                }

                if (res.Success)
                {
                    ScmServiceInfo info = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    if (info.IsRunning && info.ProcessId != 0)
                    {
                        StartPipeSubscription(info.ProcessId);
                    }
                }
                else
                {
                    SetHomeError(res.ErrorCode, res.NativeErrorCode, false);
                }

                RaiseStateChanged();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Win32Exception ex)
            {
                BraltiErrorCode code = ex.NativeErrorCode == 1223
                    ? BraltiErrorCode.ERR_UAC_DENIED
                    : BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                SetHomeError(code, ex.NativeErrorCode, false);
                RaiseStateChanged();
            }
            catch
            {
                SetHomeError(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, 0, false);
                RaiseStateChanged();
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task DisconnectAsync()
        {
            if (_disposed)
            {
                return;
            }

            await _commandGate.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            try
            {
                lock (_stateLock)
                {
                    if (_state.ProtectionState == ProtectionState.Disconnected ||
                        _state.ProtectionState == ProtectionState.Disconnecting)
                    {
                        return;
                    }

                    _state.ProtectionState = ProtectionState.Disconnecting;
                    _state.ActiveErrorCode = BraltiErrorCode.None;
                    _state.NativeErrorCode = 0;
                    _state.RetryAttempt = 0;
                }

                RaiseStateChanged();

                IpcOperationResult<StatusSnapshot> res =
                    await _ipcClient.DisconnectAsync(_lifetimeCts.Token).ConfigureAwait(false);

                if (res.Status != null)
                {
                    ApplySnapshot(res.Status);
                }
                else if (res.Success)
                {
                    lock (_stateLock)
                    {
                        _state.ProtectionState = ProtectionState.Disconnected;
                    }
                }

                if (!res.Success)
                {
                    SetHomeError(res.ErrorCode, res.NativeErrorCode, false);
                }
                else if (!_state.PermanentServiceEnabled)
                {
                    _ipcClient.StopSubscription();
                }

                RaiseStateChanged();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Win32Exception ex)
            {
                BraltiErrorCode code = ex.NativeErrorCode == 1223
                    ? BraltiErrorCode.ERR_UAC_DENIED
                    : BraltiErrorCode.ERR_STOP_TIMEOUT;
                SetHomeError(code, ex.NativeErrorCode, false);
                RaiseStateChanged();
            }
            catch
            {
                SetHomeError(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, false);
                RaiseStateChanged();
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task CancelRecoveryAsync()
        {
            if (_disposed)
            {
                return;
            }

            await _commandGate.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            try
            {
                IpcOperationResult<StatusSnapshot> res =
                    await _ipcClient.CancelRecoveryAsync(_lifetimeCts.Token).ConfigureAwait(false);

                if (res.Status != null)
                {
                    ApplySnapshot(res.Status);
                }
                else
                {
                    lock (_stateLock)
                    {
                        _state.ProtectionState = ProtectionState.Disconnected;
                        _state.RetryAttempt = 0;
                    }
                }

                RaiseStateChanged();
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                lock (_stateLock)
                {
                    _state.ProtectionState = ProtectionState.Disconnected;
                    _state.RetryAttempt = 0;
                }

                RaiseStateChanged();
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public void SetLanguage(string languageCode)
        {
            if (_disposed)
            {
                return;
            }

            string normalized = UiPreferences.NormalizeLanguage(languageCode);
            _localization.SetLanguage(normalized);

            lock (_stateLock)
            {
                _state.Language = normalized;
            }

            SaveUiPrefs(normalized, _prefs.AdvancedExpanded, _prefs.HasShownTrayNotice);
            RaiseStateChanged();
        }

        public void SetAdvancedExpanded(bool expanded)
        {
            if (_disposed)
            {
                return;
            }

            lock (_stateLock)
            {
                _state.AdvancedExpanded = expanded;
            }

            SaveUiPrefs(_prefs.Language, expanded, _prefs.HasShownTrayNotice);
        }

        public void MarkTrayNoticeShown()
        {
            if (_disposed)
            {
                return;
            }

            lock (_stateLock)
            {
                _state.HasShownTrayNotice = true;
            }

            SaveUiPrefs(_prefs.Language, _prefs.AdvancedExpanded, true);
        }

        public Task SetStartWithWindowsAsync(bool enabled)
        {
            if (_disposed)
            {
                return Task.FromResult(false);
            }

            lock (_stateLock)
            {
                _state.IsStartupBusy = true;
                _state.SettingsErrorCode = BraltiErrorCode.None;
                _state.SettingsNativeErrorCode = 0;
                _failedSettingsOp = FailedSettingsOperation.None;
            }

            RaiseStateChanged();

            try
            {
                _startupManager.SetEnabled(enabled, _executablePath);
                bool verified = _startupManager.IsEnabledForExecutable(_executablePath);

                lock (_stateLock)
                {
                    _state.StartWithWindowsEnabled = verified;
                    _state.IsStartupBusy = false;
                }
            }
            catch (Win32Exception ex)
            {
                BraltiErrorCode err = ex.NativeErrorCode == 1223
                    ? BraltiErrorCode.ERR_UAC_DENIED
                    : BraltiErrorCode.ERR_UNKNOWN;

                lock (_stateLock)
                {
                    _state.StartWithWindowsEnabled = ReadStartupEnabledSafe();
                    _state.IsStartupBusy = false;
                    _state.SettingsErrorCode = err;
                    _state.SettingsNativeErrorCode = ex.NativeErrorCode;
                    _failedSettingsOp = FailedSettingsOperation.StartupToggle;
                    _failedStartupEnabled = enabled;
                }
            }
            catch (UnauthorizedAccessException)
            {
                lock (_stateLock)
                {
                    _state.StartWithWindowsEnabled = ReadStartupEnabledSafe();
                    _state.IsStartupBusy = false;
                    _state.SettingsErrorCode = BraltiErrorCode.ERR_UAC_DENIED;
                    _state.SettingsNativeErrorCode = 1223;
                    _failedSettingsOp = FailedSettingsOperation.StartupToggle;
                    _failedStartupEnabled = enabled;
                }
            }
            catch
            {
                lock (_stateLock)
                {
                    _state.StartWithWindowsEnabled = ReadStartupEnabledSafe();
                    _state.IsStartupBusy = false;
                    _state.SettingsErrorCode = BraltiErrorCode.ERR_UNKNOWN;
                    _state.SettingsNativeErrorCode = 0;
                    _failedSettingsOp = FailedSettingsOperation.StartupToggle;
                    _failedStartupEnabled = enabled;
                }
            }

            RaiseStateChanged();
            return Task.FromResult(true);
        }

        public async Task SetPermanentServiceAsync(bool enabled)
        {
            if (_disposed)
            {
                return;
            }

            await _commandGate.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            try
            {
                lock (_stateLock)
                {
                    _state.IsServiceBusy = true;
                    _state.SettingsErrorCode = BraltiErrorCode.None;
                    _state.SettingsNativeErrorCode = 0;
                    _failedSettingsOp = FailedSettingsOperation.None;
                }

                RaiseStateChanged();

                IpcOperationResult<StatusSnapshot> res =
                    await _ipcClient.SetPermanentModeAsync(enabled, _lifetimeCts.Token).ConfigureAwait(false);

                if (res.Status != null)
                {
                    ApplySnapshot(res.Status);
                }

                if (res.Success)
                {
                    lock (_stateLock)
                    {
                        _state.IsServiceBusy = false;
                        if (!enabled)
                        {
                            _state.PermanentServiceEnabled = false;
                        }
                    }

                    if (enabled)
                    {
                        ScmServiceInfo info = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                        if (info.IsRunning && info.ProcessId != 0)
                        {
                            StartPipeSubscription(info.ProcessId);
                        }
                    }
                    else
                    {
                        _ipcClient.StopSubscription();
                    }
                }
                else
                {
                    ScmServiceInfo verified = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    lock (_stateLock)
                    {
                        _state.IsServiceBusy = false;
                        _state.PermanentServiceEnabled = verified.IsAutoStart;
                        _state.SettingsErrorCode = res.ErrorCode != BraltiErrorCode.None
                            ? res.ErrorCode
                            : BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                        _state.SettingsNativeErrorCode = res.NativeErrorCode;
                        _failedSettingsOp = FailedSettingsOperation.PermanentToggle;
                        _failedPermanentEnabled = enabled;
                    }
                }

                RaiseStateChanged();
            }
            catch (OperationCanceledException)
            {
                lock (_stateLock)
                {
                    _state.IsServiceBusy = false;
                }

                RaiseStateChanged();
            }
            catch (Win32Exception ex)
            {
                ScmServiceInfo verified = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                lock (_stateLock)
                {
                    _state.IsServiceBusy = false;
                    _state.PermanentServiceEnabled = verified.IsAutoStart;
                    _state.SettingsErrorCode = ex.NativeErrorCode == 1223
                        ? BraltiErrorCode.ERR_UAC_DENIED
                        : BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                    _state.SettingsNativeErrorCode = ex.NativeErrorCode;
                    _failedSettingsOp = FailedSettingsOperation.PermanentToggle;
                    _failedPermanentEnabled = enabled;
                }

                RaiseStateChanged();
            }
            catch
            {
                ScmServiceInfo verified = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                lock (_stateLock)
                {
                    _state.IsServiceBusy = false;
                    _state.PermanentServiceEnabled = verified.IsAutoStart;
                    _state.SettingsErrorCode = BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                    _state.SettingsNativeErrorCode = 0;
                    _failedSettingsOp = FailedSettingsOperation.PermanentToggle;
                    _failedPermanentEnabled = enabled;
                }

                RaiseStateChanged();
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task SavePresetOrDnsAsync(int presetIndex, DnsResolverChoice dnsResolver)
        {
            if (_disposed)
            {
                return;
            }

            if (!PresetCatalog.IsValidPresetIndex(presetIndex))
            {
                return;
            }

            await _commandGate.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            try
            {
                bool applyIfRunning;
                string existingCustomArgs;
                lock (_stateLock)
                {
                    // G1-ACT-7: NEVER auto-start protection when Disconnected or Error.
                    applyIfRunning = IsProtectionActiveForReconfigureLocked();
                    existingCustomArgs = _state.CustomArgs ?? string.Empty;
                    _state.SettingsErrorCode = BraltiErrorCode.None;
                    _state.SettingsNativeErrorCode = 0;
                    _failedSettingsOp = FailedSettingsOperation.None;

                    if (applyIfRunning)
                    {
                        _state.ProtectionState = ProtectionState.Connecting;
                        _state.ActiveErrorCode = BraltiErrorCode.None;
                    }
                }

                if (applyIfRunning)
                {
                    RaiseStateChanged();
                }

                string resolverName = dnsResolver == DnsResolverChoice.Quad9
                    ? ServiceConfig.DnsQuad9Name
                    : ServiceConfig.DnsYandexName;

                IpcOperationResult<StatusSnapshot> res = await _ipcClient.UpdateConfigAsync(
                    presetIndex,
                    resolverName,
                    existingCustomArgs,
                    applyIfRunning,
                    _lifetimeCts.Token).ConfigureAwait(false);

                if (res.Status != null)
                {
                    ApplySnapshot(res.Status);
                }

                if (!res.Success)
                {
                    if (applyIfRunning)
                    {
                        SetHomeError(res.ErrorCode, res.NativeErrorCode, false);
                    }
                    else
                    {
                        lock (_stateLock)
                        {
                            _state.SettingsErrorCode = res.ErrorCode;
                            _state.SettingsNativeErrorCode = res.NativeErrorCode;
                            _failedSettingsOp = FailedSettingsOperation.PresetOrDns;
                            _failedPresetIndex = presetIndex;
                            _failedDnsResolver = dnsResolver;
                        }
                    }
                }
                else if (applyIfRunning)
                {
                    ScmServiceInfo info = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    if (info.IsRunning && info.ProcessId != 0)
                    {
                        StartPipeSubscription(info.ProcessId);
                    }
                }

                RaiseStateChanged();
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                lock (_stateLock)
                {
                    _state.SettingsErrorCode = BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                    _state.SettingsNativeErrorCode = 0;
                    _failedSettingsOp = FailedSettingsOperation.PresetOrDns;
                    _failedPresetIndex = presetIndex;
                    _failedDnsResolver = dnsResolver;
                }

                RaiseStateChanged();
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task<string> SaveCustomArgsAsync(string rawCustomArgs)
        {
            if (_disposed)
            {
                return string.Empty;
            }

            ArgumentValidationResult validation = ArgumentValidator.Validate(rawCustomArgs);
            if (!validation.IsValid)
            {
                return validation.ValidationKey;
            }

            await _commandGate.WaitAsync(_lifetimeCts.Token).ConfigureAwait(false);
            try
            {
                bool applyIfRunning;
                DnsResolverChoice dnsResolver;
                lock (_stateLock)
                {
                    // G1-ACT-7: NEVER auto-start protection when Disconnected or Error.
                    applyIfRunning = IsProtectionActiveForReconfigureLocked();
                    dnsResolver = _state.DnsResolver;
                    _state.SettingsErrorCode = BraltiErrorCode.None;
                    _state.SettingsNativeErrorCode = 0;
                    _failedSettingsOp = FailedSettingsOperation.None;

                    if (applyIfRunning)
                    {
                        _state.ProtectionState = ProtectionState.Connecting;
                        _state.ActiveErrorCode = BraltiErrorCode.None;
                    }
                }

                if (applyIfRunning)
                {
                    RaiseStateChanged();
                }

                string resolverName = dnsResolver == DnsResolverChoice.Quad9
                    ? ServiceConfig.DnsQuad9Name
                    : ServiceConfig.DnsYandexName;

                IpcOperationResult<StatusSnapshot> res = await _ipcClient.UpdateConfigAsync(
                    PresetCatalog.CustomPresetIndex,
                    resolverName,
                    validation.NormalizedArguments,
                    applyIfRunning,
                    _lifetimeCts.Token).ConfigureAwait(false);

                if (res.Status != null)
                {
                    ApplySnapshot(res.Status);
                }

                if (!res.Success)
                {
                    if (!string.IsNullOrEmpty(res.ValidationKey))
                    {
                        RaiseStateChanged();
                        return res.ValidationKey;
                    }

                    if (applyIfRunning)
                    {
                        SetHomeError(res.ErrorCode, res.NativeErrorCode, false);
                    }
                    else
                    {
                        lock (_stateLock)
                        {
                            _state.SettingsErrorCode = res.ErrorCode;
                            _state.SettingsNativeErrorCode = res.NativeErrorCode;
                            _failedSettingsOp = FailedSettingsOperation.CustomArgs;
                            _failedCustomArgs = rawCustomArgs ?? string.Empty;
                        }
                    }

                    RaiseStateChanged();
                    return res.ErrorCode == BraltiErrorCode.ERR_INVALID_ARGS
                        ? ArgumentValidator.ValInvalidArgs
                        : string.Empty;
                }

                if (applyIfRunning)
                {
                    ScmServiceInfo info = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    if (info.IsRunning && info.ProcessId != 0)
                    {
                        StartPipeSubscription(info.ProcessId);
                    }
                }

                RaiseStateChanged();
                return string.Empty;
            }
            catch (OperationCanceledException)
            {
                return string.Empty;
            }
            catch
            {
                lock (_stateLock)
                {
                    _state.SettingsErrorCode = BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                    _state.SettingsNativeErrorCode = 0;
                    _failedSettingsOp = FailedSettingsOperation.CustomArgs;
                    _failedCustomArgs = rawCustomArgs ?? string.Empty;
                }

                RaiseStateChanged();
                return string.Empty;
            }
            finally
            {
                _commandGate.Release();
            }
        }

        public async Task RefreshLogsAsync()
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                long since;
                lock (_stateLock)
                {
                    since = _latestLogSequence;
                }

                IpcOperationResult<LogBatch> res =
                    await _ipcClient.GetLogsAsync(since, _lifetimeCts.Token).ConfigureAwait(false);

                if (res.Success && res.Value != null)
                {
                    MergeLogBatch(res.Value, since == 0);
                    RaiseLogsUpdated();
                }
            }
            catch
            {
            }
        }

        public async Task ClearLogsAsync()
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                IpcOperationResult<LogBatch> res =
                    await _ipcClient.ClearLogsAsync(_lifetimeCts.Token).ConfigureAwait(false);

                lock (_stateLock)
                {
                    _logLines.Clear();
                    _totalLogLines = 0;
                    _latestLogSequence = res.Success && res.Value != null ? res.Value.LatestSequence : 0;
                }

                RaiseLogsUpdated();
            }
            catch
            {
            }
        }

        public void DismissHomeError()
        {
            lock (_stateLock)
            {
                _state.ActiveErrorCode = BraltiErrorCode.None;
                _state.NativeErrorCode = 0;
                _state.StoppedMidSession = false;
                if (_state.ProtectionState == ProtectionState.Error)
                {
                    _state.ProtectionState = ProtectionState.Disconnected;
                }
            }

            RaiseStateChanged();
        }

        public void DismissSettingsError()
        {
            lock (_stateLock)
            {
                _state.SettingsErrorCode = BraltiErrorCode.None;
                _state.SettingsNativeErrorCode = 0;
                _state.ConfigRecovered = false;
                _failedSettingsOp = FailedSettingsOperation.None;
            }

            RaiseStateChanged();
        }

        public Task RetryLastSettingsOperationAsync()
        {
            if (_disposed)
            {
                return Task.FromResult(false);
            }

            FailedSettingsOperation op;
            bool startupTarget;
            bool permanentTarget;
            int presetIdx;
            DnsResolverChoice dnsChoice;
            string customArgs;

            lock (_stateLock)
            {
                op = _failedSettingsOp;
                startupTarget = _failedStartupEnabled;
                permanentTarget = _failedPermanentEnabled;
                presetIdx = _failedPresetIndex;
                dnsChoice = _failedDnsResolver;
                customArgs = _failedCustomArgs;
            }

            switch (op)
            {
                case FailedSettingsOperation.StartupToggle:
                    return SetStartWithWindowsAsync(startupTarget);
                case FailedSettingsOperation.PermanentToggle:
                    return SetPermanentServiceAsync(permanentTarget);
                case FailedSettingsOperation.PresetOrDns:
                    return SavePresetOrDnsAsync(presetIdx, dnsChoice);
                case FailedSettingsOperation.CustomArgs:
                    return SaveCustomArgsAsync(customArgs);
                default:
                    DismissSettingsError();
                    return Task.FromResult(false);
            }
        }

        public async Task ShutdownForAppExitAsync()
        {
            if (_disposed)
            {
                return;
            }

            bool gateAcquired = false;
            try
            {
                gateAcquired = await _commandGate.WaitAsync(2000).ConfigureAwait(false);
                bool permEnabled;
                ProtectionState curState;
                lock (_stateLock)
                {
                    permEnabled = _state.PermanentServiceEnabled;
                    curState = _state.ProtectionState;
                }

                if (permEnabled)
                {
                    return;
                }

                ScmServiceInfo info = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                if (info.IsRunning ||
                    (curState != ProtectionState.Disconnected && curState != ProtectionState.Disconnecting))
                {
                    await _ipcClient.DisconnectAsync(_lifetimeCts.Token).ConfigureAwait(false);
                }

                _ipcClient.StopSubscription();
            }
            catch
            {
            }
            finally
            {
                if (gateAcquired)
                {
                    _commandGate.Release();
                }
            }
        }

        public void RefreshStartupEnabledFlag()
        {
            bool enabled = ReadStartupEnabledSafe();
            lock (_stateLock)
            {
                _state.StartWithWindowsEnabled = enabled;
            }
        }

        private bool IsProtectionActiveForReconfigureLocked()
        {
            return _state.ProtectionState == ProtectionState.Protected ||
                   _state.ProtectionState == ProtectionState.Connecting ||
                   _state.ProtectionState == ProtectionState.Reconnecting;
        }

        private void ApplySnapshot(StatusSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            lock (_stateLock)
            {
                ProtectionState nextState = snapshot.GetProtectionState();
                BraltiErrorCode nextErr = snapshot.GetErrorCode();

                _state.ProtectionState = nextState;
                _state.PermanentServiceEnabled = snapshot.PermanentEnabled;
                _state.ActivePresetIndex = PresetCatalog.IsValidPresetIndex(snapshot.ActivePresetIndex)
                    ? snapshot.ActivePresetIndex
                    : 0;
                _state.DnsResolver = PresetCatalog.ParseDnsResolver(snapshot.DnsResolver);
                _state.CustomArgs = snapshot.CustomArgs ?? string.Empty;
                _state.RetryAttempt = snapshot.RetryAttempt;
                _state.RetryMax = snapshot.RetryMax > 0 ? snapshot.RetryMax : 3;
                _state.Version = string.IsNullOrEmpty(snapshot.Version)
                    ? BraltiConstants.AppVersion
                    : snapshot.Version;
                _state.StoppedMidSession = snapshot.StoppedMidSession;

                if (nextState == ProtectionState.Error)
                {
                    _state.ActiveErrorCode = nextErr != BraltiErrorCode.None ? nextErr : BraltiErrorCode.ERR_UNKNOWN;
                    _state.NativeErrorCode = snapshot.NativeErrorCode;
                }
                else
                {
                    _state.ActiveErrorCode = BraltiErrorCode.None;
                    _state.NativeErrorCode = 0;
                }

                if (snapshot.ConfigRecovered)
                {
                    _state.ConfigRecovered = true;
                    if (_state.SettingsErrorCode == BraltiErrorCode.None)
                    {
                        _state.SettingsErrorCode = BraltiErrorCode.ERR_CONFIG_RECOVERED;
                        _state.SettingsNativeErrorCode = 0;
                    }
                }
            }
        }

        private void SetHomeError(BraltiErrorCode errorCode, int nativeErrorCode, bool stoppedMidSession)
        {
            lock (_stateLock)
            {
                _state.ProtectionState = ProtectionState.Error;
                _state.ActiveErrorCode = errorCode != BraltiErrorCode.None ? errorCode : BraltiErrorCode.ERR_UNKNOWN;
                _state.NativeErrorCode = nativeErrorCode;
                _state.StoppedMidSession = stoppedMidSession;
                _state.RetryAttempt = 0;
            }
        }

        private void StartPipeSubscription(uint servicePid)
        {
            _ipcClient.StartSubscription(servicePid, OnSubscribedSnapshot, OnSubscriptionEnded);
        }

        private void OnSubscribedSnapshot(StatusSnapshot snapshot)
        {
            if (_disposed || snapshot == null)
            {
                return;
            }

            ApplySnapshot(snapshot);
            RaiseStateChanged();
        }

        private void OnSubscriptionEnded()
        {
            if (_disposed)
            {
                return;
            }

            // Reconcile once with SCM when pipe closes unexpectedly (zero polling).
            Task.Run(delegate
            {
                try
                {
                    ScmServiceInfo info = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    HandleScmInfoUpdate(info);
                }
                catch
                {
                }
            });
        }

        private void OnServiceWatcherChanged(object sender, ScmServiceInfo info)
        {
            if (_disposed || info == null)
            {
                return;
            }

            HandleScmInfoUpdate(info);
        }

        private void HandleScmInfoUpdate(ScmServiceInfo info)
        {
            if (_disposed || info == null)
            {
                return;
            }

            if (info.IsMarkedForDelete)
            {
                _ipcClient.StopSubscription();
                SetHomeError(BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, 1072, false);
                RaiseStateChanged();
                return;
            }

            if (!info.Exists)
            {
                _ipcClient.StopSubscription();
                SetHomeError(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, info.LastError, false);
                RaiseStateChanged();
                return;
            }

            if (info.IsStopped)
            {
                _ipcClient.StopSubscription();
                ServiceConfig cfg = ReadConfigReadOnlySafe();

                lock (_stateLock)
                {
                    _state.PermanentServiceEnabled = info.IsAutoStart;
                    _state.ActivePresetIndex = PresetCatalog.IsValidPresetIndex(cfg.PresetIndex) ? cfg.PresetIndex : 0;
                    _state.DnsResolver = cfg.GetDnsResolverChoice();
                    _state.CustomArgs = cfg.CustomArgs ?? string.Empty;

                    // Preserve explicit Error state if an error banner is already displayed.
                    if (_state.ProtectionState != ProtectionState.Error)
                    {
                        _state.ProtectionState = ProtectionState.Disconnected;
                        _state.ActiveErrorCode = BraltiErrorCode.None;
                        _state.NativeErrorCode = 0;
                        _state.RetryAttempt = 0;
                        _state.StoppedMidSession = false;
                    }
                }

                RaiseStateChanged();
                return;
            }

            if (info.IsRunning && info.ProcessId != 0)
            {
                lock (_stateLock)
                {
                    _state.PermanentServiceEnabled = info.IsAutoStart;
                }

                StartPipeSubscription(info.ProcessId);

                Task.Run(async delegate
                {
                    try
                    {
                        IpcOperationResult<StatusSnapshot> res =
                            await _ipcClient.GetStatusOrReadStoppedConfigAsync(_lifetimeCts.Token).ConfigureAwait(false);
                        if (res.Success && res.Status != null)
                        {
                            ApplySnapshot(res.Status);
                            RaiseStateChanged();
                        }
                    }
                    catch
                    {
                    }
                });
            }
        }

        private void MergeLogBatch(LogBatch batch, bool reset)
        {
            lock (_stateLock)
            {
                if (reset)
                {
                    _logLines.Clear();
                }

                if (batch.Entries != null)
                {
                    for (int i = 0; i < batch.Entries.Count; i++)
                    {
                        LogEntry entry = batch.Entries[i];
                        if (entry == null || entry.Sequence <= _latestLogSequence && !reset)
                        {
                            continue;
                        }

                        string formatted = string.IsNullOrEmpty(entry.TimestampUtc)
                            ? (entry.Text ?? string.Empty)
                            : ("[" + entry.TimestampUtc + "] " + (entry.Text ?? string.Empty));
                        _logLines.Add(formatted);
                    }
                }

                while (_logLines.Count > BoundedLogBuffer.DefaultMaxLines)
                {
                    _logLines.RemoveAt(0);
                }

                _totalLogLines = batch.TotalLines > _logLines.Count ? batch.TotalLines : _logLines.Count;
                if (batch.LatestSequence > _latestLogSequence)
                {
                    _latestLogSequence = batch.LatestSequence;
                }
            }
        }

        private void RaiseStateChanged()
        {
            EventHandler<AppUiState> handler = StateChanged;
            if (handler == null || _disposed)
            {
                return;
            }

            AppUiState snapshot = CurrentState;
            if (_dispatcher.CheckAccess())
            {
                handler(this, snapshot);
            }
            else
            {
                try
                {
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        EventHandler<AppUiState> currentHandler = StateChanged;
                        if (currentHandler != null && !_disposed)
                        {
                            currentHandler(this, snapshot);
                        }
                    }));
                }
                catch
                {
                }
            }
        }

        private void RaiseLogsUpdated()
        {
            EventHandler<LogViewSnapshot> handler = LogsUpdated;
            if (handler == null || _disposed)
            {
                return;
            }

            LogViewSnapshot snapshot = CurrentLogs;
            if (_dispatcher.CheckAccess())
            {
                handler(this, snapshot);
            }
            else
            {
                try
                {
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        EventHandler<LogViewSnapshot> currentHandler = LogsUpdated;
                        if (currentHandler != null && !_disposed)
                        {
                            currentHandler(this, snapshot);
                        }
                    }));
                }
                catch
                {
                }
            }
        }

        private void SaveUiPrefs(string language, bool advancedExpanded, bool hasShownTrayNotice)
        {
            UiPreferences next = new UiPreferences();
            next.SchemaVersion = UiPreferences.CurrentSchemaVersion;
            next.Language = UiPreferences.NormalizeLanguage(language);
            next.AdvancedExpanded = advancedExpanded;
            next.HasShownTrayNotice = hasShownTrayNotice;
            _prefs = next;

            try
            {
                _uiPrefsStore.Save(next);
            }
            catch
            {
            }
        }

        private bool ReadStartupEnabledSafe()
        {
            try
            {
                return _startupManager.IsEnabledForExecutable(_executablePath);
            }
            catch
            {
                return false;
            }
        }

        private ServiceConfig ReadConfigReadOnlySafe()
        {
            try
            {
                return _configStore.ReadReadOnly();
            }
            catch
            {
                return ServiceConfig.CreateDefault();
            }
        }

        private static LocalizationService CreateInitialLocalization(UiPrefsStore store)
        {
            try
            {
                UiPreferences prefs = store.Load();
                return new LocalizationService(prefs.Language);
            }
            catch
            {
                return new LocalizationService(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            }
        }

        private static string ResolveDefaultExecutablePath()
        {
            try
            {
                Assembly entry = Assembly.GetEntryAssembly();
                if (entry != null && !string.IsNullOrEmpty(entry.Location))
                {
                    return entry.Location;
                }
            }
            catch
            {
            }

            return Process.GetCurrentProcess().MainModule.FileName;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            try
            {
                _lifetimeCts.Cancel();
            }
            catch
            {
            }

            _serviceWatcher.ServiceChanged -= OnServiceWatcherChanged;
            _serviceWatcher.Dispose();
            _ipcClient.Dispose();

            try
            {
                _lifetimeCts.Dispose();
            }
            catch
            {
            }

            try
            {
                _commandGate.Dispose();
            }
            catch
            {
            }
        }
    }
}
