using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using BraltiDNS.Core;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;

namespace BraltiDNS.UI.Services
{
    public sealed class IpcOperationResult<T>
    {
        private IpcOperationResult(
            bool success,
            T value,
            BraltiErrorCode errorCode,
            int nativeErrorCode,
            string validationKey,
            StatusSnapshot status)
        {
            Success = success;
            Value = value;
            ErrorCode = errorCode;
            NativeErrorCode = nativeErrorCode;
            ValidationKey = validationKey ?? string.Empty;
            Status = status;
        }

        public bool Success { get; private set; }
        public T Value { get; private set; }
        public BraltiErrorCode ErrorCode { get; private set; }
        public int NativeErrorCode { get; private set; }
        public string ValidationKey { get; private set; }
        public StatusSnapshot Status { get; private set; }

        public static IpcOperationResult<T> Ok(T value, StatusSnapshot status)
        {
            return new IpcOperationResult<T>(true, value, BraltiErrorCode.None, 0, string.Empty, status);
        }

        public static IpcOperationResult<T> Fail(
            BraltiErrorCode errorCode,
            int nativeErrorCode,
            string validationKey,
            StatusSnapshot status)
        {
            return new IpcOperationResult<T>(false, default(T), errorCode, nativeErrorCode, validationKey, status);
        }
    }

    public sealed class IpcClient : IDisposable
    {
        public const int DefaultRpcTimeoutMs = 2000;
        public const int ConnectRpcTimeoutMs = 6000;
        public const int StopOrModeRpcTimeoutMs = 11000;
        public const int PipeConnectTimeoutMs = 2000;
        public const int StopPendingPreStartTimeoutMs = 5000;
        public const int StopPendingPollIntervalMs = 100;
        public const int ServiceStartWaitTimeoutMs = 5000;

        private readonly IScmClient _scmClient;
        private readonly ServiceConfigStore _configStore;
        private readonly object _subSync = new object();

        private CancellationTokenSource _subCts;
        private NamedPipeClientStream _subPipe;
        private Task _subTask;
        private bool _disposed;

        public IpcClient(IScmClient scmClient, ServiceConfigStore configStore)
        {
            if (scmClient == null)
            {
                throw new ArgumentNullException("scmClient");
            }

            if (configStore == null)
            {
                throw new ArgumentNullException("configStore");
            }

            _scmClient = scmClient;
            _configStore = configStore;
        }

        public async Task<IpcOperationResult<uint>> EnsureServiceRunningForIpcAsync(CancellationToken cancellationToken)
        {
            ScmServiceInfo info = await Task.Run(delegate
            {
                return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            }, cancellationToken).ConfigureAwait(false);

            if (!info.Exists)
            {
                if (info.IsMarkedForDelete)
                {
                    return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, 1072, string.Empty, null);
                }

                return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, info.LastError, string.Empty, null);
            }

            if (info.IsMarkedForDelete)
            {
                return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, 1072, string.Empty, null);
            }

            if (info.IsRunning && info.ProcessId != 0)
            {
                return IpcOperationResult<uint>.Ok(info.ProcessId, null);
            }

            // M-1 / Rapid Disconnect->Connect protection: wait up to 5,000 ms for SERVICE_STOP_PENDING before calling StartService.
            if (info.IsStopPending)
            {
                Stopwatch swStop = Stopwatch.StartNew();
                while (info.IsStopPending && swStop.ElapsedMilliseconds < StopPendingPreStartTimeoutMs)
                {
                    await Task.Delay(StopPendingPollIntervalMs, cancellationToken).ConfigureAwait(false);
                    info = await Task.Run(delegate
                    {
                        return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    }, cancellationToken).ConfigureAwait(false);

                    if (info.IsMarkedForDelete)
                    {
                        return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, 1072, string.Empty, null);
                    }

                    if (info.IsRunning && info.ProcessId != 0)
                    {
                        return IpcOperationResult<uint>.Ok(info.ProcessId, null);
                    }
                }

                if (info.IsStopPending)
                {
                    return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, string.Empty, null);
                }
            }

            if (info.IsStopped)
            {
                int startErr = await Task.Run(delegate
                {
                    return _scmClient.StartService(IpcSecurityHelper.ServiceName, new string[] { "--ipc-only" });
                }, cancellationToken).ConfigureAwait(false);

                if (startErr == 1223)
                {
                    return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_UAC_DENIED, 1223, string.Empty, null);
                }

                if (startErr == Win32ScmClient.ErrorServiceMarkedForDelete)
                {
                    return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, 1072, string.Empty, null);
                }

                if (startErr != Win32ScmClient.ErrorSuccess && startErr != Win32ScmClient.ErrorServiceAlreadyRunning)
                {
                    BraltiErrorCode mapped = startErr == 1058 || startErr == 1060 || startErr == 5
                        ? BraltiErrorCode.ERR_SERVICE_UNREACHABLE
                        : ErrorCodeMapper.FromWin32Error(startErr);
                    return IpcOperationResult<uint>.Fail(mapped, startErr, string.Empty, null);
                }
            }

            Stopwatch swStart = Stopwatch.StartNew();
            while (swStart.ElapsedMilliseconds < ServiceStartWaitTimeoutMs)
            {
                info = await Task.Run(delegate
                {
                    return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                }, cancellationToken).ConfigureAwait(false);

                if (info.IsMarkedForDelete)
                {
                    return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, 1072, string.Empty, null);
                }

                if (info.IsRunning && info.ProcessId != 0)
                {
                    return IpcOperationResult<uint>.Ok(info.ProcessId, null);
                }

                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }

            return IpcOperationResult<uint>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, 0, string.Empty, null);
        }

        public async Task<IpcOperationResult<StatusSnapshot>> GetStatusOrReadStoppedConfigAsync(CancellationToken cancellationToken)
        {
            ScmServiceInfo info = await Task.Run(delegate
            {
                return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            }, cancellationToken).ConfigureAwait(false);

            if (!info.Exists)
            {
                ServiceConfig fallbackCfg = ReadConfigReadOnlySafe();
                StatusSnapshot offlineSnapshot = BuildStoppedSnapshot(info, fallbackCfg);
                BraltiErrorCode err = info.IsMarkedForDelete
                    ? BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE
                    : BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                return IpcOperationResult<StatusSnapshot>.Fail(err, info.LastError, string.Empty, offlineSnapshot);
            }

            if (info.IsMarkedForDelete)
            {
                ServiceConfig fallbackCfg = ReadConfigReadOnlySafe();
                return IpcOperationResult<StatusSnapshot>.Fail(
                    BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE,
                    1072,
                    string.Empty,
                    BuildStoppedSnapshot(info, fallbackCfg));
            }

            // M-4: When service is STOPPED, read service_config.json directly without waking the service.
            if (info.IsStopped || info.IsStopPending)
            {
                ServiceConfig stoppedCfg = ReadConfigReadOnlySafe();
                StatusSnapshot stoppedSnapshot = BuildStoppedSnapshot(info, stoppedCfg);
                return IpcOperationResult<StatusSnapshot>.Ok(stoppedSnapshot, stoppedSnapshot);
            }

            if (info.State == ScmServiceState.StartPending)
            {
                IpcOperationResult<uint> waitRes = await EnsureServiceRunningForIpcAsync(cancellationToken).ConfigureAwait(false);
                if (!waitRes.Success)
                {
                    return IpcOperationResult<StatusSnapshot>.Fail(waitRes.ErrorCode, waitRes.NativeErrorCode, string.Empty, null);
                }

                return await SendStatusRpcAsync(IpcRequest.Create(IpcCommand.GetStatus), DefaultRpcTimeoutMs, waitRes.Value, cancellationToken).ConfigureAwait(false);
            }

            return await SendStatusRpcAsync(IpcRequest.Create(IpcCommand.GetStatus), DefaultRpcTimeoutMs, info.ProcessId, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IpcOperationResult<StatusSnapshot>> ConnectAsync(CancellationToken cancellationToken)
        {
            IpcOperationResult<uint> wakeResult = await EnsureServiceRunningForIpcAsync(cancellationToken).ConfigureAwait(false);
            if (!wakeResult.Success)
            {
                return IpcOperationResult<StatusSnapshot>.Fail(wakeResult.ErrorCode, wakeResult.NativeErrorCode, string.Empty, null);
            }

            return await SendStatusRpcAsync(
                IpcRequest.Create(IpcCommand.Connect),
                ConnectRpcTimeoutMs,
                wakeResult.Value,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<IpcOperationResult<StatusSnapshot>> DisconnectAsync(CancellationToken cancellationToken)
        {
            ScmServiceInfo info = await Task.Run(delegate
            {
                return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            }, cancellationToken).ConfigureAwait(false);

            if (!info.Exists)
            {
                return IpcOperationResult<StatusSnapshot>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, info.LastError, string.Empty, null);
            }

            if (info.IsStopped)
            {
                StatusSnapshot alreadyStopped = BuildStoppedSnapshot(info, ReadConfigReadOnlySafe());
                return IpcOperationResult<StatusSnapshot>.Ok(alreadyStopped, alreadyStopped);
            }

            if (info.IsStopPending)
            {
                bool stopped = await Task.Run(delegate
                {
                    return _scmClient.WaitForState(IpcSecurityHelper.ServiceName, ScmServiceState.Stopped, StopOrModeRpcTimeoutMs, 100);
                }, cancellationToken).ConfigureAwait(false);

                if (stopped)
                {
                    ScmServiceInfo fresh = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                    StatusSnapshot stoppedSnap = BuildStoppedSnapshot(fresh, ReadConfigReadOnlySafe());
                    return IpcOperationResult<StatusSnapshot>.Ok(stoppedSnap, stoppedSnap);
                }

                return IpcOperationResult<StatusSnapshot>.Fail(BraltiErrorCode.ERR_STOP_TIMEOUT, 0, string.Empty, null);
            }

            return await SendStatusRpcAsync(
                IpcRequest.Create(IpcCommand.Disconnect),
                StopOrModeRpcTimeoutMs,
                info.ProcessId,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<IpcOperationResult<StatusSnapshot>> CancelRecoveryAsync(CancellationToken cancellationToken)
        {
            ScmServiceInfo info = await Task.Run(delegate
            {
                return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            }, cancellationToken).ConfigureAwait(false);

            if (!info.Exists || !info.IsRunning || info.ProcessId == 0)
            {
                StatusSnapshot stoppedSnap = BuildStoppedSnapshot(info, ReadConfigReadOnlySafe());
                return IpcOperationResult<StatusSnapshot>.Ok(stoppedSnap, stoppedSnap);
            }

            return await SendStatusRpcAsync(
                IpcRequest.Create(IpcCommand.CancelRecovery),
                DefaultRpcTimeoutMs,
                info.ProcessId,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<IpcOperationResult<StatusSnapshot>> UpdateConfigAsync(
            int presetIndex,
            string dnsResolver,
            string customArgs,
            bool applyIfRunning,
            CancellationToken cancellationToken)
        {
            ScmServiceInfo initialInfo = await Task.Run(delegate
            {
                return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            }, cancellationToken).ConfigureAwait(false);

            bool wasStopped = initialInfo.IsStopped || initialInfo.IsStopPending;

            IpcOperationResult<uint> wakeResult = await EnsureServiceRunningForIpcAsync(cancellationToken).ConfigureAwait(false);
            if (!wakeResult.Success)
            {
                return IpcOperationResult<StatusSnapshot>.Fail(wakeResult.ErrorCode, wakeResult.NativeErrorCode, string.Empty, null);
            }

            IpcRequest req = IpcRequest.Create(IpcCommand.UpdateConfig);
            req.PresetIndex = presetIndex;
            req.DnsResolver = dnsResolver ?? ServiceConfig.DnsYandexName;
            req.CustomArgs = customArgs ?? string.Empty;
            req.ApplyIfRunning = applyIfRunning;

            int timeoutMs = applyIfRunning ? ConnectRpcTimeoutMs : DefaultRpcTimeoutMs;
            IpcOperationResult<StatusSnapshot> result = await SendStatusRpcAsync(
                req,
                timeoutMs,
                wakeResult.Value,
                cancellationToken).ConfigureAwait(false);

            bool shouldReleaseIdle = !applyIfRunning &&
                (wasStopped || (result.Status != null && result.Status.GetProtectionState() == ProtectionState.Disconnected));

            if (shouldReleaseIdle)
            {
                await ReleaseIdleBestEffortAsync(wakeResult.Value, cancellationToken).ConfigureAwait(false);
            }

            return result;
        }

        public async Task<IpcOperationResult<StatusSnapshot>> SetPermanentModeAsync(bool enabled, CancellationToken cancellationToken)
        {
            IpcOperationResult<uint> wakeResult = await EnsureServiceRunningForIpcAsync(cancellationToken).ConfigureAwait(false);
            if (!wakeResult.Success)
            {
                return IpcOperationResult<StatusSnapshot>.Fail(wakeResult.ErrorCode, wakeResult.NativeErrorCode, string.Empty, null);
            }

            IpcRequest req = IpcRequest.Create(IpcCommand.SetPermanentMode);
            req.PermanentEnabled = enabled;

            return await SendStatusRpcAsync(
                req,
                StopOrModeRpcTimeoutMs,
                wakeResult.Value,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<IpcOperationResult<LogBatch>> GetLogsAsync(long sinceSequence, CancellationToken cancellationToken)
        {
            ScmServiceInfo info = await Task.Run(delegate
            {
                return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            }, cancellationToken).ConfigureAwait(false);

            if (!info.Exists || !info.IsRunning || info.ProcessId == 0)
            {
                LogBatch empty = new LogBatch();
                empty.LatestSequence = sinceSequence;
                return IpcOperationResult<LogBatch>.Ok(empty, null);
            }

            IpcRequest req = IpcRequest.Create(IpcCommand.GetLogs);
            req.SinceSequence = sinceSequence;

            IpcOperationResult<IpcResponse> respRes = await SendRawRpcAsync(
                req,
                DefaultRpcTimeoutMs,
                info.ProcessId,
                cancellationToken).ConfigureAwait(false);

            if (!respRes.Success)
            {
                return IpcOperationResult<LogBatch>.Fail(respRes.ErrorCode, respRes.NativeErrorCode, respRes.ValidationKey, respRes.Status);
            }

            LogBatch batch = respRes.Value != null && respRes.Value.Logs != null
                ? respRes.Value.Logs
                : new LogBatch();
            return IpcOperationResult<LogBatch>.Ok(batch, respRes.Status);
        }

        public async Task<IpcOperationResult<LogBatch>> ClearLogsAsync(CancellationToken cancellationToken)
        {
            ScmServiceInfo info = await Task.Run(delegate
            {
                return _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
            }, cancellationToken).ConfigureAwait(false);

            if (!info.Exists || !info.IsRunning || info.ProcessId == 0)
            {
                return IpcOperationResult<LogBatch>.Ok(new LogBatch(), null);
            }

            IpcRequest req = IpcRequest.Create(IpcCommand.ClearLogs);
            IpcOperationResult<IpcResponse> respRes = await SendRawRpcAsync(
                req,
                DefaultRpcTimeoutMs,
                info.ProcessId,
                cancellationToken).ConfigureAwait(false);

            if (!respRes.Success)
            {
                return IpcOperationResult<LogBatch>.Fail(respRes.ErrorCode, respRes.NativeErrorCode, respRes.ValidationKey, respRes.Status);
            }

            LogBatch batch = respRes.Value != null && respRes.Value.Logs != null
                ? respRes.Value.Logs
                : new LogBatch();
            return IpcOperationResult<LogBatch>.Ok(batch, respRes.Status);
        }

        public void StartSubscription(uint expectedServicePid, Action<StatusSnapshot> onSnapshot, Action onEnded)
        {
            if (_disposed || expectedServicePid == 0 || onSnapshot == null)
            {
                return;
            }

            lock (_subSync)
            {
                if (_subCts != null && _subTask != null && !_subTask.IsCompleted)
                {
                    return;
                }

                StopSubscriptionInternal();

                CancellationTokenSource cts = new CancellationTokenSource();
                _subCts = cts;
                _subTask = Task.Run(delegate
                {
                    return RunSubscriptionLoopAsync(expectedServicePid, onSnapshot, onEnded, cts.Token);
                });
            }
        }

        public void StopSubscription()
        {
            lock (_subSync)
            {
                StopSubscriptionInternal();
            }
        }

        private void StopSubscriptionInternal()
        {
            if (_subCts != null)
            {
                try
                {
                    _subCts.Cancel();
                }
                catch
                {
                }

                _subCts.Dispose();
                _subCts = null;
            }

            if (_subPipe != null)
            {
                try
                {
                    _subPipe.Dispose();
                }
                catch
                {
                }

                _subPipe = null;
            }
        }

        private async Task RunSubscriptionLoopAsync(
            uint expectedServicePid,
            Action<StatusSnapshot> onSnapshot,
            Action onEnded,
            CancellationToken cancellationToken)
        {
            NamedPipeClientStream pipe = null;
            try
            {
                pipe = await ConnectAndVerifyPipeAsync(expectedServicePid, cancellationToken).ConfigureAwait(false);
                if (pipe == null)
                {
                    return;
                }

                lock (_subSync)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        pipe.Dispose();
                        return;
                    }

                    _subPipe = pipe;
                }

                IpcRequest subReq = IpcRequest.Create(IpcCommand.Subscribe);
                await IpcFraming.WriteMessageWithTimeoutAsync(pipe, subReq, DefaultRpcTimeoutMs, cancellationToken).ConfigureAwait(false);

                while (!cancellationToken.IsCancellationRequested)
                {
                    byte[] payload = await IpcFraming.ReadFrameAsync(pipe, cancellationToken).ConfigureAwait(false);
                    if (payload == null)
                    {
                        break;
                    }

                    StatusSnapshot snapshot = DecodeSubscriptionSnapshot(payload);
                    if (snapshot != null)
                    {
                        onSnapshot(snapshot);
                    }
                }
            }
            catch
            {
                // Subscription ended due to pipe closure, service stop, or cancellation.
            }
            finally
            {
                lock (_subSync)
                {
                    if (object.ReferenceEquals(_subPipe, pipe))
                    {
                        _subPipe = null;
                    }
                }

                if (pipe != null)
                {
                    try
                    {
                        pipe.Dispose();
                    }
                    catch
                    {
                    }
                }

                if (!cancellationToken.IsCancellationRequested && onEnded != null)
                {
                    try
                    {
                        onEnded();
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static StatusSnapshot DecodeSubscriptionSnapshot(byte[] payload)
        {
            try
            {
                IpcResponse wrapped = IpcFraming.Deserialize<IpcResponse>(payload);
                if (wrapped != null && wrapped.Status != null)
                {
                    return wrapped.Status;
                }
            }
            catch
            {
            }

            try
            {
                StatusSnapshot direct = IpcFraming.Deserialize<StatusSnapshot>(payload);
                if (direct != null && !string.IsNullOrEmpty(direct.State))
                {
                    return direct;
                }
            }
            catch
            {
            }

            return null;
        }

        private async Task ReleaseIdleBestEffortAsync(uint expectedServicePid, CancellationToken cancellationToken)
        {
            try
            {
                ScmServiceInfo info = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                if (!info.IsRunning || info.ProcessId == 0)
                {
                    return;
                }

                uint pid = info.ProcessId != 0 ? info.ProcessId : expectedServicePid;
                await SendRawRpcAsync(IpcRequest.Create(IpcCommand.ReleaseIdle), DefaultRpcTimeoutMs, pid, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Best-effort idle release; service also enforces 15s idle watchdog.
            }
        }

        private async Task<IpcOperationResult<StatusSnapshot>> SendStatusRpcAsync(
            IpcRequest request,
            int timeoutMs,
            uint expectedServicePid,
            CancellationToken cancellationToken)
        {
            IpcOperationResult<IpcResponse> raw = await SendRawRpcAsync(
                request,
                timeoutMs,
                expectedServicePid,
                cancellationToken).ConfigureAwait(false);

            if (!raw.Success)
            {
                return IpcOperationResult<StatusSnapshot>.Fail(raw.ErrorCode, raw.NativeErrorCode, raw.ValidationKey, raw.Status);
            }

            StatusSnapshot status = raw.Value != null ? raw.Value.Status : null;
            return IpcOperationResult<StatusSnapshot>.Ok(status, status);
        }

        private async Task<IpcOperationResult<IpcResponse>> SendRawRpcAsync(
            IpcRequest request,
            int timeoutMs,
            uint expectedServicePid,
            CancellationToken cancellationToken)
        {
            if (expectedServicePid == 0)
            {
                ScmServiceInfo refreshed = _scmClient.QueryServiceInfo(IpcSecurityHelper.ServiceName);
                expectedServicePid = refreshed.ProcessId;
                if (expectedServicePid == 0)
                {
                    return IpcOperationResult<IpcResponse>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, refreshed.LastError, string.Empty, null);
                }
            }

            NamedPipeClientStream pipe = null;
            try
            {
                pipe = await ConnectAndVerifyPipeAsync(expectedServicePid, cancellationToken).ConfigureAwait(false);
                if (pipe == null)
                {
                    // M-1: Aborted with zero bytes written on PID or LocalSystem SID verification failure.
                    return IpcOperationResult<IpcResponse>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, 0, string.Empty, null);
                }

                await IpcFraming.WriteMessageWithTimeoutAsync(pipe, request, DefaultRpcTimeoutMs, cancellationToken).ConfigureAwait(false);
                IpcResponse response = await IpcFraming.ReadMessageWithTimeoutAsync<IpcResponse>(pipe, timeoutMs, cancellationToken).ConfigureAwait(false);

                if (response == null)
                {
                    return IpcOperationResult<IpcResponse>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, 0, string.Empty, null);
                }

                if (!response.Success)
                {
                    BraltiErrorCode err = response.GetErrorCode();
                    if (err == BraltiErrorCode.None)
                    {
                        err = BraltiErrorCode.ERR_UNKNOWN;
                    }

                    return IpcOperationResult<IpcResponse>.Fail(err, response.NativeErrorCode, response.ValidationKey, response.Status);
                }

                return IpcOperationResult<IpcResponse>.Ok(response, response.Status);
            }
            catch (Win32Exception ex)
            {
                BraltiErrorCode mapped = ex.NativeErrorCode == 1223
                    ? BraltiErrorCode.ERR_UAC_DENIED
                    : BraltiErrorCode.ERR_SERVICE_UNREACHABLE;
                return IpcOperationResult<IpcResponse>.Fail(mapped, ex.NativeErrorCode, string.Empty, null);
            }
            catch (TimeoutException)
            {
                BraltiErrorCode timeoutErr = string.Equals(request.Command, IpcCommand.Connect, StringComparison.Ordinal)
                    ? BraltiErrorCode.ERR_STARTUP_TIMEOUT
                    : (string.Equals(request.Command, IpcCommand.Disconnect, StringComparison.Ordinal)
                        ? BraltiErrorCode.ERR_STOP_TIMEOUT
                        : BraltiErrorCode.ERR_SERVICE_UNREACHABLE);
                return IpcOperationResult<IpcResponse>.Fail(timeoutErr, 0, string.Empty, null);
            }
            catch (UnauthorizedAccessException)
            {
                return IpcOperationResult<IpcResponse>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, 5, string.Empty, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return IpcOperationResult<IpcResponse>.Fail(BraltiErrorCode.ERR_SERVICE_UNREACHABLE, 0, string.Empty, null);
            }
            finally
            {
                if (pipe != null)
                {
                    try
                    {
                        pipe.Dispose();
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static async Task<NamedPipeClientStream> ConnectAndVerifyPipeAsync(
            uint expectedServicePid,
            CancellationToken cancellationToken)
        {
            NamedPipeClientStream pipe = new NamedPipeClientStream(
                ".",
                IpcSecurityHelper.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous,
                TokenImpersonationLevel.Identification);

            try
            {
                await Task.Run(delegate
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int remaining = PipeConnectTimeoutMs - (int)sw.ElapsedMilliseconds;
                        if (remaining <= 0)
                        {
                            throw new TimeoutException("Timed out connecting to IPC pipe.");
                        }

                        try
                        {
                            pipe.Connect(Math.Min(remaining, 500));
                            break;
                        }
                        catch (TimeoutException)
                        {
                            if (sw.ElapsedMilliseconds >= PipeConnectTimeoutMs)
                            {
                                throw;
                            }
                        }
                        catch (FileNotFoundException)
                        {
                            if (sw.ElapsedMilliseconds >= PipeConnectTimeoutMs)
                            {
                                throw;
                            }

                            Thread.Sleep(50);
                        }
                        catch (IOException)
                        {
                            if (sw.ElapsedMilliseconds >= PipeConnectTimeoutMs)
                            {
                                throw;
                            }

                            Thread.Sleep(50);
                        }
                    }
                }, cancellationToken).ConfigureAwait(false);

                // M-1: Strictly verify server PID and LocalSystem owner SID BEFORE writing any frame.
                if (!IpcSecurityHelper.VerifyPipeServerIdentity(pipe.SafePipeHandle, expectedServicePid, true))
                {
                    pipe.Dispose();
                    return null;
                }

                return pipe;
            }
            catch
            {
                pipe.Dispose();
                return null;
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

        private static StatusSnapshot BuildStoppedSnapshot(ScmServiceInfo info, ServiceConfig config)
        {
            ServiceConfig safeCfg = config ?? ServiceConfig.CreateDefault();
            StatusSnapshot snapshot = new StatusSnapshot();
            snapshot.SetProtectionState(ProtectionState.Disconnected);
            snapshot.PermanentEnabled = info != null && info.IsAutoStart;
            snapshot.ActivePresetIndex = safeCfg.PresetIndex;
            snapshot.DnsResolver = safeCfg.DnsResolver ?? ServiceConfig.DnsYandexName;
            snapshot.CustomArgs = safeCfg.CustomArgs ?? string.Empty;
            snapshot.Version = BraltiConstants.AppVersion;
            return snapshot;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            StopSubscription();
        }
    }
}
