using System;
using System.Runtime.Serialization;

namespace BraltiDNS.Core.Models
{
    [DataContract]
    public sealed class ServiceConfig
    {
        public const int CurrentSchemaVersion = 1;
        public const string DnsYandexName = "Yandex";
        public const string DnsQuad9Name = "Quad9";

        public ServiceConfig()
        {
            SchemaVersion = CurrentSchemaVersion;
            PresetIndex = 0;
            DnsResolver = DnsYandexName;
            CustomArgs = string.Empty;
        }

        [DataMember(Name = "schemaVersion", Order = 1)]
        public int SchemaVersion { get; set; }

        [DataMember(Name = "presetIndex", Order = 2)]
        public int PresetIndex { get; set; }

        [DataMember(Name = "dnsResolver", Order = 3)]
        public string DnsResolver { get; set; }

        [DataMember(Name = "customArgs", Order = 4)]
        public string CustomArgs { get; set; }

        public DnsResolverChoice GetDnsResolverChoice()
        {
            if (string.Equals(DnsResolver, DnsQuad9Name, StringComparison.OrdinalIgnoreCase))
            {
                return DnsResolverChoice.Quad9;
            }

            return DnsResolverChoice.Yandex;
        }

        public void SetDnsResolverChoice(DnsResolverChoice choice)
        {
            DnsResolver = choice == DnsResolverChoice.Quad9 ? DnsQuad9Name : DnsYandexName;
        }

        public ServiceConfig Clone()
        {
            ServiceConfig copy = new ServiceConfig();
            copy.SchemaVersion = SchemaVersion;
            copy.PresetIndex = PresetIndex;
            copy.DnsResolver = DnsResolver ?? DnsYandexName;
            copy.CustomArgs = CustomArgs ?? string.Empty;
            return copy;
        }

        public static ServiceConfig CreateDefault()
        {
            return new ServiceConfig();
        }
    }
}
