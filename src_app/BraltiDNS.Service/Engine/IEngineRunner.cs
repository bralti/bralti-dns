using System;

namespace BraltiDNS.Service.Engine
{
    public interface IEngineProcess : IDisposable
    {
        int ProcessId { get; }
        bool HasExited { get; }
        int ExitCode { get; }
        bool UsedConPty { get; }

        event Action<string> OutputLineReceived;
        event Action<int> Exited;

        void StartReadingOutput();
        bool SendCtrlC();
        void ForceTerminate();
        bool WaitForExit(int timeoutMs);
    }

    public interface IEngineRunner
    {
        IEngineProcess StartEngine(string executablePath, string arguments, string workingDirectory);
        int KillOrphanGoodbyedpiProcesses(int trackedPid, int waitMs);
        bool FileExists(string path);
    }
}
