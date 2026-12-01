using System;
using System.ServiceProcess;
using BraltiDNS.Core.Storage;

namespace BraltiDNS.Service
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0 &&
                string.Equals(args[0], "--migrate-legacy-ini", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
                {
                    Console.Error.WriteLine("Usage: BraltiDnsService.exe --migrate-legacy-ini <iniPath>");
                    return 1;
                }

                try
                {
                    string targetPath = ServiceConfigStore.GetDefaultConfigPath();
                    ConfigLoadResult result = ServiceConfigStore.MigrateLegacyIni(args[1], targetPath);
                    if (result.WasRecovered && !string.IsNullOrEmpty(result.WarningMessage))
                    {
                        Console.WriteLine(result.WarningMessage);
                    }

                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Legacy migration failed: " + ex.Message);
                    return 1;
                }
            }

            ServiceBase.Run(new BraltiServiceHost());
            return 0;
        }
    }
}
