using System;
using System.Diagnostics;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using BraltiDNS.Core;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Service.Engine;
using BraltiDNS.Service.Ipc;
using BraltiDNS.Service.Scm;

namespace BraltiDNS.Service
{
    public sealed class BraltiServiceHost : ServiceBase
    {
        private BoundedLogBuffer _logBuffer;
        private ServiceOrchestrator _orchestrator;
        private IpcPipeServer _pipeServer;
        private int _selfStopSignaled;

        public BraltiServiceHost()
        {
            ServiceName = IpcSecurityHelper.ServiceName;
            CanStop = true;
            CanShutdown = true;
            CanPauseAndContinue = false;
            AutoLog = false;
        }

        protected override void OnStart(string[] args)
        {
            bool startedIpcOnly = HasIpcOnlyArgument(args);

            _logBuffer = new BoundedLogBuffer();
            ServiceConfigStore configStore = new ServiceConfigStore();
            Win32ScmClient scmClient = new Win32ScmClient();
            ScmSelfConfigurator scmSelfConfig = new ScmSelfConfigurator();
            ConPtyEngineRunner engineRunner = new ConPtyEngineRunner(_logBuffer);

            OrchestratorOptions options = new OrchestratorOptions();
            options.OnSelfStopRequested = ScheduleSelfStopAfterReply;

            _orchestrator = new ServiceOrchestrator(
                configStore,
                engineRunner,
                scmClient,
                scmSelfConfig,
                _logBuffer,
                options);

            _orchestrator.StatusChanged += OnStatusChanged;
            _orchestrator.Initialize(startedIpcOnly);

            _pipeServer = new IpcPipeServer(
                _orchestrator,
                _logBuffer,
                IpcSecurityHelper.PipeName,
                WriteCriticalEventLog);

            try
            {
                _pipeServer.Start();
            }
            catch (UnauthorizedAccessException)
            {
                ExitCode = 5; // ERROR_ACCESS_DENIED
                CleanupComponents();
                throw;
            }
            catch
            {
                ExitCode = 1;
                CleanupComponents();
                throw;
            }

            if (!startedIpcOnly)
            {
                // Non-blocking boot / sc start launch so SCM OnStart returns well below 250 ms.
                Task.Run(delegate()
                {
                    return _orchestrator.ConnectAsync(CancellationToken.None);
                });
            }
            else
            {
                // Idle --ipc-only wake: trim working set immediately while awaiting IPC commands.
                MemoryTrimmer.TrimCurrentProcessWorkingSet(false);
            }
        }

        protected override void OnStop()
        {
            RequestAdditionalTime(10000);
            StopSupervisor();
        }

        protected override void OnShutdown()
        {
            RequestAdditionalTime(10000);
            StopSupervisor();
        }

        private void StopSupervisor()
        {
            ServiceOrchestrator orchestrator = _orchestrator;
            if (orchestrator != null)
            {
                try
                {
                    orchestrator.OnScmStopAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    WriteCriticalEventLog("OnScmStopAsync encountered an error: " + ex.Message);
                }
            }

            CleanupComponents();
        }

        private void CleanupComponents()
        {
            if (_orchestrator != null)
            {
                _orchestrator.StatusChanged -= OnStatusChanged;
            }

            if (_pipeServer != null)
            {
                try
                {
                    _pipeServer.Dispose();
                }
                catch
                {
                }

                _pipeServer = null;
            }

            if (_orchestrator != null)
            {
                try
                {
                    _orchestrator.Dispose();
                }
                catch
                {
                }

                _orchestrator = null;
            }
        }

        private void OnStatusChanged(StatusSnapshot snapshot)
        {
            if (snapshot != null && snapshot.GetProtectionState() == ProtectionState.Disconnected)
            {
                MemoryTrimmer.TrimCurrentProcessWorkingSet(false);
            }
        }

        private void ScheduleSelfStopAfterReply()
        {
            if (Interlocked.Exchange(ref _selfStopSignaled, 1) != 0)
            {
                return;
            }

            // Allow in-flight Disconnect / SetPermanentMode(false) / ReleaseIdle reply frame to flush.
            Task.Run(async delegate()
            {
                try
                {
                    await Task.Delay(75).ConfigureAwait(false);
                    Stop();
                }
                catch (Exception ex)
                {
                    WriteCriticalEventLog("Self-stop transition failed: " + ex.Message);
                }
            });
        }

        private static bool HasIpcOnlyArgument(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--ipc-only", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void WriteCriticalEventLog(string message)
        {
            try
            {
                if (!EventLog.SourceExists(BraltiConstants.EventLogSource))
                {
                    EventLog.CreateEventSource(BraltiConstants.EventLogSource, "Application");
                }

                EventLog.WriteEntry(
                    BraltiConstants.EventLogSource,
                    message ?? "Critical BraltiDnsService error.",
                    EventLogEntryType.Error);
            }
            catch
            {
            }
        }
    }
}
