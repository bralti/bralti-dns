using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Security.AccessControl;
using System.Threading;
using System.Threading.Tasks;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Validation;
using Microsoft.Win32.SafeHandles;

namespace BraltiDNS.Service.Ipc
{
    public sealed class IpcPipeServer : IDisposable
    {
        private sealed class SubscriberRegistration : IDisposable
        {
            private readonly ConcurrentQueue<StatusSnapshot> _queue = new ConcurrentQueue<StatusSnapshot>();
            private readonly SemaphoreSlim _signal = new SemaphoreSlim(0);
            private readonly object _sync = new object();
            private bool _disposed;

            public void Enqueue(StatusSnapshot snapshot)
            {
                if (snapshot == null)
                {
                    return;
                }

                lock (_sync)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    // Bound queue depth to avoid unbounded memory growth on slow readers.
                    if (_queue.Count >= 16)
                    {
                        StatusSnapshot dropped;
                        _queue.TryDequeue(out dropped);
                    }

                    _queue.Enqueue(snapshot.Clone());
                    _signal.Release();
                }
            }

            public async Task<StatusSnapshot> DequeueAsync(CancellationToken cancellationToken)
            {
                while (true)
                {
                    await _signal.WaitAsync(cancellationToken).ConfigureAwait(false);
                    StatusSnapshot item;
                    if (_queue.TryDequeue(out item))
                    {
                        return item;
                    }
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

                _signal.Dispose();
            }
        }

        private readonly ServiceOrchestrator _orchestrator;
        private readonly BoundedLogBuffer _logBuffer;
        private readonly string _pipeName;
        private readonly int _maxInstances;
        private readonly Action<string> _securityFaultLogger;
        private readonly PipeSecurity _overridePipeSecurity;
        private readonly object _sync = new object();
        private readonly List<NamedPipeServerStream> _activeStreams = new List<NamedPipeServerStream>();
        private readonly List<SubscriberRegistration> _subscribers = new List<SubscriberRegistration>();
        private readonly List<Task> _workerTasks = new List<Task>();

        private CancellationTokenSource _serverCts;
        private PipeSecurity _pipeSecurity;
        private bool _started;
        private bool _disposed;

        public IpcPipeServer(
            ServiceOrchestrator orchestrator,
            BoundedLogBuffer logBuffer)
            : this(orchestrator, logBuffer, IpcSecurityHelper.PipeName, null, null)
        {
        }

        public IpcPipeServer(
            ServiceOrchestrator orchestrator,
            BoundedLogBuffer logBuffer,
            string pipeName,
            Action<string> securityFaultLogger)
            : this(orchestrator, logBuffer, pipeName, securityFaultLogger, null)
        {
        }

        public IpcPipeServer(
            ServiceOrchestrator orchestrator,
            BoundedLogBuffer logBuffer,
            string pipeName,
            Action<string> securityFaultLogger,
            PipeSecurity overridePipeSecurityForTests)
        {
            if (orchestrator == null)
            {
                throw new ArgumentNullException("orchestrator");
            }

            if (string.IsNullOrWhiteSpace(pipeName))
            {
                throw new ArgumentNullException("pipeName");
            }

            if (overridePipeSecurityForTests != null &&
                string.Equals(pipeName, IpcSecurityHelper.PipeName, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "Overriding PipeSecurity is forbidden for the production IPC pipe.",
                    "overridePipeSecurityForTests");
            }

            _orchestrator = orchestrator;
            _logBuffer = logBuffer ?? new BoundedLogBuffer();
            _pipeName = pipeName;
            _maxInstances = IpcSecurityHelper.DefaultMaxPipeInstances;
            _securityFaultLogger = securityFaultLogger;
            _overridePipeSecurity = overridePipeSecurityForTests;
        }

        public string PipeName
        {
            get { return _pipeName; }
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException("IpcPipeServer");
                }

                if (_started)
                {
                    return;
                }

                _pipeSecurity = _overridePipeSecurity ?? IpcSecurityHelper.CreatePipeSecurity();

                // M-1: Instance 0 MUST be created with FILE_FLAG_FIRST_PIPE_INSTANCE so
                // an unprivileged rogue process cannot squat on the named pipe before SCM starts.
                int lastWin32Error;
                SafePipeHandle firstHandle = IpcSecurityHelper.CreateFirstInstanceNamedPipe(
                    _pipeName,
                    _maxInstances,
                    IpcSecurityHelper.DefaultOutBufferSize,
                    IpcSecurityHelper.DefaultInBufferSize,
                    _pipeSecurity,
                    out lastWin32Error);

                if (firstHandle == null || firstHandle.IsInvalid)
                {
                    string faultMsg = "Security fault: failed to acquire first pipe instance '" + _pipeName +
                                      "' with FILE_FLAG_FIRST_PIPE_INSTANCE (Win32 error " + lastWin32Error + ").";
                    LogSecurityFault(faultMsg);

                    if (lastWin32Error == 5)
                    {
                        throw new UnauthorizedAccessException(faultMsg);
                    }

                    throw new IOException(faultMsg);
                }

                NamedPipeServerStream firstStream = null;
                List<NamedPipeServerStream> initialStreams = new List<NamedPipeServerStream>(_maxInstances);
                try
                {
                    firstStream = new NamedPipeServerStream(
                        PipeDirection.InOut,
                        true,
                        false,
                        firstHandle);
                    initialStreams.Add(firstStream);

                    // Create instances 1..3 ONLY after instance 0 succeeded.
                    for (int i = 1; i < _maxInstances; i++)
                    {
                        NamedPipeServerStream extra = CreateReplacementStream();
                        initialStreams.Add(extra);
                    }
                }
                catch
                {
                    for (int i = 0; i < initialStreams.Count; i++)
                    {
                        DisposeStreamQuietly(initialStreams[i]);
                    }

                    if (firstStream == null && firstHandle != null)
                    {
                        firstHandle.Dispose();
                    }

                    throw;
                }

                _serverCts = new CancellationTokenSource();
                _started = true;
                _orchestrator.StatusChanged += OnOrchestratorStatusChanged;

                for (int i = 0; i < initialStreams.Count; i++)
                {
                    NamedPipeServerStream stream = initialStreams[i];
                    RegisterActiveStream(stream);
                    Task worker = Task.Run(delegate()
                    {
                        return ListenSlotAsync(stream, _serverCts.Token);
                    });
                    _workerTasks.Add(worker);
                }
            }

            _logBuffer.Append("[service] IPC named pipe server listening on \\\\.\\pipe\\" + _pipeName);
        }

        public void Dispose()
        {
            CancellationTokenSource cts;
            List<NamedPipeServerStream> streamsToDispose;
            List<SubscriberRegistration> subsToDispose;
            Task[] workers;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                cts = _serverCts;
                _serverCts = null;
                streamsToDispose = new List<NamedPipeServerStream>(_activeStreams);
                _activeStreams.Clear();
                subsToDispose = new List<SubscriberRegistration>(_subscribers);
                _subscribers.Clear();
                workers = _workerTasks.ToArray();
                _workerTasks.Clear();
            }

            _orchestrator.StatusChanged -= OnOrchestratorStatusChanged;

            if (cts != null)
            {
                try
                {
                    cts.Cancel();
                }
                catch
                {
                }
            }

            for (int i = 0; i < streamsToDispose.Count; i++)
            {
                DisposeStreamQuietly(streamsToDispose[i]);
            }

            for (int i = 0; i < subsToDispose.Count; i++)
            {
                try
                {
                    subsToDispose[i].Dispose();
                }
                catch
                {
                }
            }

            try
            {
                if (workers.Length > 0)
                {
                    Task.WaitAll(workers, 1000);
                }
            }
            catch
            {
            }

            if (cts != null)
            {
                cts.Dispose();
            }
        }

        private NamedPipeServerStream CreateReplacementStream()
        {
            return new NamedPipeServerStream(
                _pipeName,
                PipeDirection.InOut,
                _maxInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                IpcSecurityHelper.DefaultInBufferSize,
                IpcSecurityHelper.DefaultOutBufferSize,
                _pipeSecurity);
        }

        private async Task ListenSlotAsync(NamedPipeServerStream initialStream, CancellationToken ct)
        {
            NamedPipeServerStream currentStream = initialStream;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (currentStream == null)
                    {
                        currentStream = CreateReplacementStream();
                        RegisterActiveStream(currentStream);
                    }

                    await WaitForConnectionAsync(currentStream, ct).ConfigureAwait(false);
                    if (ct.IsCancellationRequested)
                    {
                        break;
                    }

                    await HandleClientSessionAsync(currentStream, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    if (ct.IsCancellationRequested)
                    {
                        break;
                    }
                }
                catch (IOException)
                {
                }
                catch (Exception ex)
                {
                    _logBuffer.Append("[ipc] Pipe listener slot error: " + ex.Message);
                }
                finally
                {
                    if (currentStream != null)
                    {
                        UnregisterActiveStream(currentStream);
                        DisposeStreamQuietly(currentStream);
                        currentStream = null;
                    }
                }
            }
        }

        private async Task HandleClientSessionAsync(NamedPipeServerStream stream, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && stream.IsConnected)
            {
                IpcRequest request;
                try
                {
                    request = await IpcFraming.ReadMessageAsync<IpcRequest>(stream, ct).ConfigureAwait(false);
                }
                catch (InvalidDataException)
                {
                    // Oversized (>64KB) or malformed frame: drop connection immediately.
                    return;
                }
                catch (EndOfStreamException)
                {
                    return;
                }
                catch (SerializationException)
                {
                    return;
                }

                if (request == null)
                {
                    return;
                }

                if (string.Equals(request.Command, IpcCommand.Subscribe, StringComparison.OrdinalIgnoreCase))
                {
                    await HandleSubscribeSessionAsync(stream, request, ct).ConfigureAwait(false);
                    return;
                }

                IpcResponse response = await DispatchCommandAsync(request, ct).ConfigureAwait(false);
                await IpcFraming.WriteMessageWithTimeoutAsync(stream, response, 2000, ct).ConfigureAwait(false);
            }
        }

        private async Task HandleSubscribeSessionAsync(
            NamedPipeServerStream stream,
            IpcRequest request,
            CancellationToken ct)
        {
            SubscriberRegistration reg = new SubscriberRegistration();
            lock (_sync)
            {
                if (_disposed)
                {
                    reg.Dispose();
                    return;
                }

                _subscribers.Add(reg);
            }

            try
            {
                // Push initial snapshot immediately upon subscription.
                IpcResponse initial = IpcResponse.Ok(request.CorrelationId, _orchestrator.GetStatusSnapshot());
                await IpcFraming.WriteMessageWithTimeoutAsync(stream, initial, 2000, ct).ConfigureAwait(false);

                while (!ct.IsCancellationRequested && stream.IsConnected)
                {
                    StatusSnapshot nextSnapshot = await reg.DequeueAsync(ct).ConfigureAwait(false);
                    IpcResponse pushFrame = IpcResponse.Ok(request.CorrelationId, nextSnapshot);
                    await IpcFraming.WriteMessageWithTimeoutAsync(stream, pushFrame, 2000, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (TimeoutException)
            {
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                lock (_sync)
                {
                    _subscribers.Remove(reg);
                }

                reg.Dispose();
            }
        }

        private async Task<IpcResponse> DispatchCommandAsync(IpcRequest request, CancellationToken ct)
        {
            string cmd = request.Command ?? string.Empty;
            string corrId = request.CorrelationId ?? string.Empty;

            if (string.Equals(cmd, IpcCommand.GetStatus, StringComparison.OrdinalIgnoreCase))
            {
                return IpcResponse.Ok(corrId, _orchestrator.GetStatusSnapshot());
            }

            if (string.Equals(cmd, IpcCommand.Connect, StringComparison.OrdinalIgnoreCase))
            {
                OrchestratorResult res = await _orchestrator.ConnectAsync(ct).ConfigureAwait(false);
                return ToIpcResponse(corrId, res);
            }

            if (string.Equals(cmd, IpcCommand.Disconnect, StringComparison.OrdinalIgnoreCase))
            {
                OrchestratorResult res = await _orchestrator.DisconnectAsync(true).ConfigureAwait(false);
                return ToIpcResponse(corrId, res);
            }

            if (string.Equals(cmd, IpcCommand.CancelRecovery, StringComparison.OrdinalIgnoreCase))
            {
                OrchestratorResult res = await _orchestrator.CancelRecoveryAsync().ConfigureAwait(false);
                return ToIpcResponse(corrId, res);
            }

            if (string.Equals(cmd, IpcCommand.UpdateConfig, StringComparison.OrdinalIgnoreCase))
            {
                OrchestratorResult res = await _orchestrator.UpdateConfigAsync(
                    request.PresetIndex,
                    request.DnsResolver,
                    request.CustomArgs,
                    request.ApplyIfRunning).ConfigureAwait(false);
                return ToIpcResponse(corrId, res);
            }

            if (string.Equals(cmd, IpcCommand.SetPermanentMode, StringComparison.OrdinalIgnoreCase))
            {
                OrchestratorResult res = await _orchestrator.SetPermanentModeAsync(request.PermanentEnabled).ConfigureAwait(false);
                return ToIpcResponse(corrId, res);
            }

            if (string.Equals(cmd, IpcCommand.GetLogs, StringComparison.OrdinalIgnoreCase))
            {
                LogBatch batch = _orchestrator.GetLogs(request.SinceSequence);
                return IpcResponse.OkLogs(corrId, batch);
            }

            if (string.Equals(cmd, IpcCommand.ClearLogs, StringComparison.OrdinalIgnoreCase))
            {
                _orchestrator.ClearLogs();
                LogBatch emptyBatch = _orchestrator.GetLogs(0);
                return IpcResponse.OkLogs(corrId, emptyBatch);
            }

            if (string.Equals(cmd, IpcCommand.ReleaseIdle, StringComparison.OrdinalIgnoreCase))
            {
                await _orchestrator.ReleaseIdleAsync().ConfigureAwait(false);
                return IpcResponse.Ok(corrId, _orchestrator.GetStatusSnapshot());
            }

            return IpcResponse.Fail(
                corrId,
                BraltiErrorCode.ERR_INVALID_ARGS,
                0,
                ArgumentValidator.ValInvalidArgs,
                _orchestrator.GetStatusSnapshot());
        }

        private static IpcResponse ToIpcResponse(string correlationId, OrchestratorResult res)
        {
            if (res.Success &&
                (res.Status == null || res.Status.GetProtectionState() != ProtectionState.Error))
            {
                return IpcResponse.Ok(correlationId, res.Status);
            }

            BraltiErrorCode errCode = res.ErrorCode != BraltiErrorCode.None
                ? res.ErrorCode
                : (res.Status != null ? res.Status.GetErrorCode() : BraltiErrorCode.ERR_UNKNOWN);
            int nativeCode = res.NativeErrorCode != 0
                ? res.NativeErrorCode
                : (res.Status != null ? res.Status.NativeErrorCode : 0);

            return IpcResponse.Fail(correlationId, errCode, nativeCode, res.ValidationKey, res.Status);
        }

        private void OnOrchestratorStatusChanged(StatusSnapshot snapshot)
        {
            SubscriberRegistration[] snapshotList;
            lock (_sync)
            {
                if (_disposed || _subscribers.Count == 0)
                {
                    return;
                }

                snapshotList = _subscribers.ToArray();
            }

            for (int i = 0; i < snapshotList.Length; i++)
            {
                snapshotList[i].Enqueue(snapshot);
            }
        }

        private static async Task WaitForConnectionAsync(NamedPipeServerStream stream, CancellationToken ct)
        {
            Task waitTask = Task.Factory.FromAsync(
                stream.BeginWaitForConnection,
                stream.EndWaitForConnection,
                null);

            Task ignoredContinuation = waitTask.ContinueWith(
                delegate(Task t)
                {
                    Exception ignored = t.Exception;
                },
                TaskContinuationOptions.OnlyOnFaulted);
            if (ignoredContinuation == null)
            {
                return;
            }

            if (!ct.CanBeCanceled)
            {
                await waitTask.ConfigureAwait(false);
                return;
            }

            TaskCompletionSource<bool> cancelTcs = new TaskCompletionSource<bool>();
            using (ct.Register(delegate()
            {
                cancelTcs.TrySetResult(true);
            }))
            {
                Task finished = await Task.WhenAny(waitTask, cancelTcs.Task).ConfigureAwait(false);
                if (finished != waitTask)
                {
                    ct.ThrowIfCancellationRequested();
                }

                await waitTask.ConfigureAwait(false);
            }
        }

        private void RegisterActiveStream(NamedPipeServerStream stream)
        {
            lock (_sync)
            {
                _activeStreams.Add(stream);
            }
        }

        private void UnregisterActiveStream(NamedPipeServerStream stream)
        {
            lock (_sync)
            {
                _activeStreams.Remove(stream);
            }
        }

        private static void DisposeStreamQuietly(NamedPipeServerStream stream)
        {
            if (stream == null)
            {
                return;
            }

            try
            {
                if (stream.IsConnected)
                {
                    stream.Disconnect();
                }
            }
            catch
            {
            }

            try
            {
                stream.Dispose();
            }
            catch
            {
            }
        }

        private void LogSecurityFault(string message)
        {
            _logBuffer.Append("[security] " + message);
            if (_securityFaultLogger != null)
            {
                try
                {
                    _securityFaultLogger(message);
                }
                catch
                {
                }
            }
        }
    }
}
