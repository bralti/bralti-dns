namespace BraltiDNS.Core.SystemIntegration
{
    public enum ScmServiceState
    {
        NotInstalled = 0,
        Stopped = 1,
        StartPending = 2,
        StopPending = 3,
        Running = 4,
        ContinuePending = 5,
        PausePending = 6,
        Paused = 7,
        MarkedForDelete = 8
    }

    public enum ScmStartType
    {
        Unknown = -1,
        Boot = 0,
        System = 1,
        AutoStart = 2,
        DemandStart = 3,
        Disabled = 4
    }

    public sealed class ScmServiceInfo
    {
        public ScmServiceInfo()
        {
            State = ScmServiceState.NotInstalled;
            StartType = ScmStartType.Unknown;
        }

        public bool Exists { get; set; }
        public ScmServiceState State { get; set; }
        public ScmStartType StartType { get; set; }
        public uint ProcessId { get; set; }
        public uint Win32ExitCode { get; set; }
        public int LastError { get; set; }

        public bool IsRunning
        {
            get { return Exists && State == ScmServiceState.Running; }
        }

        public bool IsStopped
        {
            get { return Exists && State == ScmServiceState.Stopped; }
        }

        public bool IsStopPending
        {
            get { return Exists && State == ScmServiceState.StopPending; }
        }

        public bool IsMarkedForDelete
        {
            get { return State == ScmServiceState.MarkedForDelete || LastError == 1072; }
        }

        public bool IsAutoStart
        {
            get { return Exists && StartType == ScmStartType.AutoStart; }
        }
    }
}
