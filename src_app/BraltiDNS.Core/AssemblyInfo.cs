using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("BraltiDNS.Core")]
[assembly: AssemblyDescription("Shared contracts, validation, storage, IPC, and SCM integration for BraltiDNS")]
[assembly: AssemblyCompany("Bralti")]
[assembly: AssemblyProduct("BraltiDNS")]
[assembly: AssemblyCopyright("Copyright (c) BraltiDNS Contributors. Apache 2.0")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]
[assembly: ComVisible(false)]

namespace BraltiDNS.Core
{
    public static class BraltiConstants
    {
        public const string AppName = "BraltiDNS";
        public const string AppVersion = "2.0.0";
        public const string WebsiteUrl = "https://bralti.com";
        public const string EventLogSource = "BraltiDNS";
        public const string ProgramDataSubDir = "BraltiDNS";
        public const string LocalAppDataSubDir = "BraltiDNS";
        public const string ServiceConfigFileName = "service_config.json";
        public const string UiPrefsFileName = "ui_prefs.json";
        public const string LegacyIniFileName = "braltidns_config.ini";
    }
}
