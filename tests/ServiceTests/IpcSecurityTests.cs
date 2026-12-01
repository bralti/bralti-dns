using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Core.Validation;
using BraltiDNS.Service;
using BraltiDNS.Service.Engine;
using BraltiDNS.Service.Ipc;
using BraltiDNS.Service.Scm;
using Microsoft.Win32.SafeHandles;

namespace BraltiDNS.Tests
{
    public static class IpcSecurityTests
    {
        private sealed class FakeScmClient : IScmClient
        {
            public ScmServiceInfo QueryServiceInfo(string serviceName)
            {
                ScmServiceInfo info = new ScmServiceInfo();
                info.Exists = true;
                info.State = ScmServiceState.Running;
                info.StartType = ScmStartType.DemandStart;
                return info;
            }

            public bool ServiceExists(string serviceName)
            {
                return true;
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
                return true;
            }
        }

        private sealed class FakeSelfConfigurator : IScmSelfConfigurator
        {
            public bool ConfigurePermanentMode(bool permanentEnabled, out int win32ErrorCode)
            {
                win32ErrorCode = 0;
                return true;
            }
        }

        private sealed class FakeEngineRunner : IEngineRunner
        {
            public IEngineProcess StartEngine(string executablePath, string arguments, string workingDirectory)
            {
                throw new InvalidOperationException("Not expected to start real engine in IPC security test.");
            }

            public int KillOrphanGoodbyedpiProcesses(int trackedPid, int waitMs)
            {
                return 0;
            }

            public bool FileExists(string path)
            {
                return false;
            }
        }

        public static void RunAll(Action<string, bool, string> record)
        {
            RunTest(record, "IpcSecurity.FirstPipeInstanceRejectsPreSquattedPipe", TestFirstPipeInstanceRejectsPreSquattedPipe);
            RunTest(record, "IpcSecurity.PipeSecurityAclAudit", TestPipeSecurityAclAudit);
            RunTest(record, "IpcSecurity.ServiceSddlLeastPrivilegeAudit", TestServiceSddlLeastPrivilegeAudit);
            RunTest(record, "IpcSecurity.PipeServerRoundTripSubscribeAndFrameCap", TestPipeServerRoundTripSubscribeAndFrameCap);
            RunTest(record, "IpcSecurity.PrivilegedOwnerSidValidation", TestPrivilegedOwnerSidValidation);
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

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Assertion failed: " + message);
            }
        }

        private static void TestFirstPipeInstanceRejectsPreSquattedPipe()
        {
            string testPipeName = "BraltiDNS_SquatTest_" + Guid.NewGuid().ToString("N");
            string tempDir = Path.Combine(Path.GetTempPath(), "BraltiIpcSquat_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                // Rogue process creates instance 0 of the named pipe first.
                using (NamedPipeServerStream roguePipe = new NamedPipeServerStream(
                    testPipeName,
                    PipeDirection.InOut,
                    IpcSecurityHelper.DefaultMaxPipeInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous))
                {
                    int win32Err;
                    PipeSecurity sec = IpcSecurityHelper.CreatePipeSecurity();
                    SafePipeHandle handle = IpcSecurityHelper.CreateFirstInstanceNamedPipe(
                        testPipeName,
                        IpcSecurityHelper.DefaultMaxPipeInstances,
                        IpcSecurityHelper.DefaultOutBufferSize,
                        IpcSecurityHelper.DefaultInBufferSize,
                        sec,
                        out win32Err);

                    Assert(handle == null, "CreateFirstInstanceNamedPipe must reject pre-squatted pipe.");
                    Assert(win32Err == 5, "Expected ERROR_ACCESS_DENIED (5) on squatted pipe, got " + win32Err);

                    BoundedLogBuffer log = new BoundedLogBuffer();
                    OrchestratorOptions opts = new OrchestratorOptions();
                    opts.IdleWatchdogTimeoutMs = 60000;
                    using (ServiceOrchestrator orch = new ServiceOrchestrator(
                        new ServiceConfigStore(Path.Combine(tempDir, "service_config.json")),
                        new FakeEngineRunner(),
                        new FakeScmClient(),
                        new FakeSelfConfigurator(),
                        log,
                        opts))
                    {
                        orch.Initialize(true);
                        List<string> securityFaults = new List<string>();
                        using (IpcPipeServer server = new IpcPipeServer(
                            orch,
                            log,
                            testPipeName,
                            delegate(string msg) { securityFaults.Add(msg); }))
                        {
                            bool threwUnauthorized = false;
                            try
                            {
                                server.Start();
                            }
                            catch (UnauthorizedAccessException)
                            {
                                threwUnauthorized = true;
                            }

                            Assert(threwUnauthorized, "IpcPipeServer.Start must throw UnauthorizedAccessException on squatted pipe.");
                            Assert(securityFaults.Count == 1, "Security fault logger must be invoked once.");
                        }
                    }
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch
                {
                }
            }
        }

        private static void TestPipeSecurityAclAudit()
        {
            PipeSecurity sec = IpcSecurityHelper.CreatePipeSecurity();
            Assert(sec.AreAccessRulesProtected, "PipeSecurity must protect ACL from inheritance.");

            AuthorizationRuleCollection rules = sec.GetAccessRules(true, false, typeof(SecurityIdentifier));
            SecurityIdentifier localSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            SecurityIdentifier interactive = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);
            SecurityIdentifier world = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
            SecurityIdentifier network = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);
            SecurityIdentifier authUsers = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);

            bool sawSystem = false;
            bool sawAdmins = false;
            bool sawInteractive = false;

            foreach (PipeAccessRule rule in rules)
            {
                SecurityIdentifier sid = rule.IdentityReference as SecurityIdentifier;
                Assert(sid != null, "Rule SID must not be null.");
                Assert(!sid.Equals(world), "PipeSecurity must have ZERO Everyone (WorldSid) ACEs.");
                Assert(!sid.Equals(network), "PipeSecurity must have ZERO NetworkSid ACEs.");
                Assert(!sid.Equals(authUsers), "PipeSecurity must have ZERO AuthenticatedUserSid ACEs.");
                Assert(rule.AccessControlType == AccessControlType.Allow, "Expected Allow rule.");

                if (sid.Equals(localSystem))
                {
                    sawSystem = true;
                    Assert((rule.PipeAccessRights & PipeAccessRights.FullControl) == PipeAccessRights.FullControl,
                        "LocalSystem must have FullControl.");
                }
                else if (sid.Equals(admins))
                {
                    sawAdmins = true;
                    Assert((rule.PipeAccessRights & PipeAccessRights.FullControl) == PipeAccessRights.FullControl,
                        "Administrators must have FullControl.");
                }
                else if (sid.Equals(interactive))
                {
                    sawInteractive = true;
                    PipeAccessRights expected = PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions;
                    Assert((rule.PipeAccessRights & expected) == expected,
                        "InteractiveSid must have ReadWrite | ReadPermissions (G3-ACT-1).");
                    Assert((rule.PipeAccessRights & PipeAccessRights.ChangePermissions) == 0 &&
                           (rule.PipeAccessRights & PipeAccessRights.TakeOwnership) == 0 &&
                           (rule.PipeAccessRights & PipeAccessRights.CreateNewInstance) == 0,
                        "InteractiveSid must NOT hold ChangePermissions, TakeOwnership, or CreateNewInstance.");
                }
                else
                {
                    throw new InvalidOperationException("Unexpected SID in PipeSecurity: " + sid.Value);
                }
            }

            Assert(sawSystem && sawAdmins && sawInteractive, "Must contain System, Admins, and Interactive ACEs.");
        }

        private static void TestServiceSddlLeastPrivilegeAudit()
        {
            string sddl = IpcSecurityHelper.ServiceSddl;
            Assert(!string.IsNullOrEmpty(sddl), "ServiceSddl must not be empty.");

            // Validate SDDL parses cleanly via RawSecurityDescriptor.
            RawSecurityDescriptor sd = new RawSecurityDescriptor(sddl);
            Assert(sd.DiscretionaryAcl != null && sd.DiscretionaryAcl.Count == 3,
                "ServiceSddl must define exactly 3 DACL ACEs (SY, BA, IU).");

            // Extract the IU ACE section from SDDL and verify zero forbidden rights.
            int iuIndex = sddl.IndexOf(";;;IU)", StringComparison.Ordinal);
            Assert(iuIndex > 0, "ServiceSddl must contain an Interactive User (IU) ACE.");
            int aceStart = sddl.LastIndexOf("(A;;", iuIndex, StringComparison.Ordinal);
            Assert(aceStart >= 0, "Malformed IU ACE in ServiceSddl.");
            string iuAce = sddl.Substring(aceStart, iuIndex - aceStart + 6);

            // IU must hold ONLY QUERY_CONFIG (CC), QUERY_STATUS (LC), START (RP), STOP (WP), INTERROGATE (LO).
            string[] requiredRights = new string[] { "CC", "LC", "RP", "WP", "LO" };
            for (int i = 0; i < requiredRights.Length; i++)
            {
                Assert(iuAce.IndexOf(requiredRights[i], StringComparison.Ordinal) >= 0,
                    "IU ACE missing required right " + requiredRights[i] + ": " + iuAce);
            }

            // IU must hold ZERO CHANGE_CONFIG (DC), DELETE (SD), WRITE_DAC (WD), WRITE_OWNER (WO), or Generic All (GA).
            string[] forbiddenRights = new string[] { "DC", "SD", "WD", "WO", "GA", "GW", "RC" };
            for (int i = 0; i < forbiddenRights.Length; i++)
            {
                Assert(iuAce.IndexOf(forbiddenRights[i], StringComparison.Ordinal) < 0,
                    "IU ACE contains prohibited privileged right " + forbiddenRights[i] + ": " + iuAce);
            }

            // Confirm no Everyone (WD) or Network (NU) SIDs in SDDL.
            Assert(sddl.IndexOf(";;;WD)", StringComparison.Ordinal) < 0, "ServiceSddl must not grant rights to Everyone (WD).");
            Assert(sddl.IndexOf(";;;NU)", StringComparison.Ordinal) < 0, "ServiceSddl must not grant rights to Network (NU).");
        }

        private static void TestPipeServerRoundTripSubscribeAndFrameCap()
        {
            string testPipeName = "BraltiDNS_TestPipe_" + Guid.NewGuid().ToString("N");
            string tempDir = Path.Combine(Path.GetTempPath(), "BraltiPipeTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                BoundedLogBuffer log = new BoundedLogBuffer();
                OrchestratorOptions opts = new OrchestratorOptions();
                opts.IdleWatchdogTimeoutMs = 60000;

                using (ServiceOrchestrator orch = new ServiceOrchestrator(
                    new ServiceConfigStore(Path.Combine(tempDir, "service_config.json")),
                    new FakeEngineRunner(),
                    new FakeScmClient(),
                    new FakeSelfConfigurator(),
                    log,
                    opts))
                {
                    orch.Initialize(true);
                    PipeSecurity testPipeSec = IpcSecurityHelper.CreatePipeSecurity();
                    SecurityIdentifier currentUser = WindowsIdentity.GetCurrent().User;
                    if (currentUser != null)
                    {
                        testPipeSec.AddAccessRule(new PipeAccessRule(
                            currentUser,
                            PipeAccessRights.FullControl,
                            AccessControlType.Allow));
                    }

                    using (IpcPipeServer server = new IpcPipeServer(orch, log, testPipeName, null, testPipeSec))
                    {
                        server.Start();

                        // 1. Standard RPC GetStatus + UpdateConfig + GetLogs + ClearLogs
                        using (NamedPipeClientStream client = new NamedPipeClientStream(
                            ".",
                            testPipeName,
                            PipeDirection.InOut,
                            PipeOptions.Asynchronous,
                            TokenImpersonationLevel.Identification))
                        {
                            client.Connect(2000);

                            IpcRequest statusReq = IpcRequest.Create(IpcCommand.GetStatus);
                            IpcFraming.WriteMessage(client, statusReq);
                            IpcResponse statusResp = IpcFraming.ReadMessage<IpcResponse>(client);
                            Assert(statusResp != null && statusResp.Success, "GetStatus must succeed.");
                            Assert(statusResp.Status.GetProtectionState() == ProtectionState.Disconnected, "Initial state Disconnected.");

                            IpcRequest badUpd = IpcRequest.Create(IpcCommand.UpdateConfig);
                            badUpd.PresetIndex = 5;
                            badUpd.CustomArgs = "--bl secret.txt";
                            IpcFraming.WriteMessage(client, badUpd);
                            IpcResponse badResp = IpcFraming.ReadMessage<IpcResponse>(client);
                            Assert(badResp != null && !badResp.Success, "Restricted custom arg must fail over IPC.");
                            Assert(badResp.ValidationKey == ArgumentValidator.ValRestrictedFlag, "ValidationKey must match.");

                            IpcRequest goodUpd = IpcRequest.Create(IpcCommand.UpdateConfig);
                            goodUpd.PresetIndex = 2;
                            goodUpd.DnsResolver = "Quad9";
                            goodUpd.ApplyIfRunning = true;
                            IpcFraming.WriteMessage(client, goodUpd);
                            IpcResponse goodResp = IpcFraming.ReadMessage<IpcResponse>(client);
                            Assert(goodResp != null && goodResp.Success, "Valid UpdateConfig must succeed.");
                            Assert(goodResp.Status.ActivePresetIndex == 2 && goodResp.Status.DnsResolver == "Quad9",
                                "Updated preset/DNS reflected in response.");

                            IpcRequest logsReq = IpcRequest.Create(IpcCommand.GetLogs);
                            IpcFraming.WriteMessage(client, logsReq);
                            IpcResponse logsResp = IpcFraming.ReadMessage<IpcResponse>(client);
                            Assert(logsResp != null && logsResp.Success && logsResp.Logs != null && logsResp.Logs.Entries.Count > 0,
                                "GetLogs must return log entries.");

                            IpcRequest clearReq = IpcRequest.Create(IpcCommand.ClearLogs);
                            IpcFraming.WriteMessage(client, clearReq);
                            IpcResponse clearResp = IpcFraming.ReadMessage<IpcResponse>(client);
                            Assert(clearResp != null && clearResp.Success && clearResp.Logs != null && clearResp.Logs.Entries.Count == 0,
                                "ClearLogs must return empty batch.");
                        }

                        // 2. Subscribe push stream receives live transition update
                        using (NamedPipeClientStream subClient = new NamedPipeClientStream(
                            ".",
                            testPipeName,
                            PipeDirection.InOut,
                            PipeOptions.Asynchronous,
                            TokenImpersonationLevel.Identification))
                        {
                            subClient.Connect(2000);
                            IpcRequest subReq = IpcRequest.Create(IpcCommand.Subscribe);
                            IpcFraming.WriteMessage(subClient, subReq);

                            IpcResponse initialPush = IpcFraming.ReadMessage<IpcResponse>(subClient);
                            Assert(initialPush != null && initialPush.Success && initialPush.Status.ActivePresetIndex == 2,
                                "Subscribe must push initial snapshot.");

                            // Trigger an UpdateConfig from another request and verify push notification arrives.
                            using (NamedPipeClientStream rpc2 = new NamedPipeClientStream(
                                ".",
                                testPipeName,
                                PipeDirection.InOut,
                                PipeOptions.Asynchronous,
                                TokenImpersonationLevel.Identification))
                            {
                                rpc2.Connect(2000);
                                IpcRequest upd2 = IpcRequest.Create(IpcCommand.UpdateConfig);
                                upd2.PresetIndex = 4;
                                upd2.DnsResolver = "Yandex";
                                IpcFraming.WriteMessage(rpc2, upd2);
                                IpcResponse upd2Resp = IpcFraming.ReadMessage<IpcResponse>(rpc2);
                                Assert(upd2Resp != null && upd2Resp.Success, "Second UpdateConfig must succeed.");
                            }

                            IpcResponse livePush = IpcFraming.ReadMessageWithTimeoutAsync<IpcResponse>(
                                subClient,
                                1500,
                                CancellationToken.None).GetAwaiter().GetResult();
                            Assert(livePush != null && livePush.Success && livePush.Status.ActivePresetIndex == 4,
                                "Subscribe stream must push live status snapshot within timeout.");
                        }

                        // 3. Oversized (> 64 KB) frame header is rejected cleanly without crashing server.
                        using (NamedPipeClientStream dosClient = new NamedPipeClientStream(
                            ".",
                            testPipeName,
                            PipeDirection.InOut,
                            PipeOptions.Asynchronous,
                            TokenImpersonationLevel.Identification))
                        {
                            dosClient.Connect(2000);
                            byte[] oversizedHeader = BitConverter.GetBytes((uint)(IpcFraming.MaxFrameBytes + 1));
                            dosClient.Write(oversizedHeader, 0, 4);
                            dosClient.Flush();

                            int b = dosClient.ReadByte();
                            Assert(b == -1, "Server must close pipe on > 64 KB frame length.");
                        }

                        // Verify server remains healthy for subsequent clients.
                        using (NamedPipeClientStream postDos = new NamedPipeClientStream(
                            ".",
                            testPipeName,
                            PipeDirection.InOut,
                            PipeOptions.Asynchronous,
                            TokenImpersonationLevel.Identification))
                        {
                            postDos.Connect(2000);
                            IpcFraming.WriteMessage(postDos, IpcRequest.Create(IpcCommand.GetStatus));
                            IpcResponse okAfterDos = IpcFraming.ReadMessage<IpcResponse>(postDos);
                            Assert(okAfterDos != null && okAfterDos.Success, "Pipe server must remain operational after oversized frame rejection.");
                        }
                    }
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch
                {
                }
            }
        }

        private static void TestPrivilegedOwnerSidValidation()
        {
            SecurityIdentifier localSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            SecurityIdentifier interactive = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);
            SecurityIdentifier world = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
            SecurityIdentifier currentUser = WindowsIdentity.GetCurrent().User;

            Assert(!IpcSecurityHelper.IsTrustedPrivilegedOwnerSid(null), "Null owner SID must be rejected.");
            Assert(IpcSecurityHelper.IsTrustedPrivilegedOwnerSid(localSystem), "LocalSystemSid must be trusted.");
            Assert(IpcSecurityHelper.IsTrustedPrivilegedOwnerSid(admins), "BuiltinAdministratorsSid must be trusted.");
            Assert(!IpcSecurityHelper.IsTrustedPrivilegedOwnerSid(interactive), "InteractiveSid must be rejected.");
            Assert(!IpcSecurityHelper.IsTrustedPrivilegedOwnerSid(world), "WorldSid must be rejected.");
            if (currentUser != null &&
                !currentUser.IsWellKnown(WellKnownSidType.LocalSystemSid) &&
                !currentUser.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))
            {
                Assert(!IpcSecurityHelper.IsTrustedPrivilegedOwnerSid(currentUser), "Standard user SID must be rejected.");
            }
        }
    }
}
