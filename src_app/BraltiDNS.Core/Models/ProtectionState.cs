namespace BraltiDNS.Core.Models
{
    public enum ProtectionState
    {
        Disconnected = 0,
        Connecting = 1,
        Protected = 2,
        Disconnecting = 3,
        Reconnecting = 4,
        Error = 5
    }

    public enum DnsResolverChoice
    {
        Yandex = 0,
        Quad9 = 1
    }

    public enum StopReason
    {
        None = 0,
        UserIpc = 1,
        ScmStop = 2,
        Reconfigure = 3,
        PreFlightFailure = 4
    }
}
