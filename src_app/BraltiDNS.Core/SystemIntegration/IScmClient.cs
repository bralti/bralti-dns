namespace BraltiDNS.Core.SystemIntegration
{
    public interface IScmClient
    {
        ScmServiceInfo QueryServiceInfo(string serviceName);
        bool ServiceExists(string serviceName);
        int StartService(string serviceName, string[] args);
        int StopService(string serviceName);
        bool WaitForState(string serviceName, ScmServiceState targetState, int timeoutMs, int pollIntervalMs);
    }
}
