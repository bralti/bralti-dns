namespace BraltiDNS.Service.Scm
{
    public interface IScmSelfConfigurator
    {
        bool ConfigurePermanentMode(bool permanentEnabled, out int win32ErrorCode);
    }
}
