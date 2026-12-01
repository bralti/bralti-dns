using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using BraltiDNS.Core.Models;

namespace BraltiDNS.Core.Presets
{
    public sealed class PresetDefinition
    {
        public PresetDefinition(
            int index,
            string key,
            string nameResourceKey,
            string descResourceKey,
            string baseFlags,
            bool isCustom)
        {
            Index = index;
            Key = key;
            NameResourceKey = nameResourceKey;
            DescResourceKey = descResourceKey;
            BaseFlags = baseFlags;
            IsCustom = isCustom;
        }

        public int Index { get; private set; }
        public string Key { get; private set; }
        public string NameResourceKey { get; private set; }
        public string DescResourceKey { get; private set; }
        public string BaseFlags { get; private set; }
        public bool IsCustom { get; private set; }
    }

    public static class PresetCatalog
    {
        public const int MinPresetIndex = 0;
        public const int MaxPresetIndex = 5;
        public const int CustomPresetIndex = 5;

        public const string YandexDnsTemplate =
            "--dns-addr 77.88.8.8 --dns-port 1253 --dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253";

        public const string Quad9DnsTemplate =
            "--dns-addr 9.9.9.9 --dns-port 9953 --dnsv6-addr 2620:fe::fe --dnsv6-port 9953";

        public const string DefaultCustomArgsPlaceholder =
            "-5 --set-ttl 5 --dns-addr 77.88.8.8 --dns-port 1253";

        private static readonly ReadOnlyCollection<PresetDefinition> Presets =
            new ReadOnlyCollection<PresetDefinition>(new PresetDefinition[]
            {
                new PresetDefinition(
                    0,
                    "TurkeyStandard",
                    "Settings.Preset.0.Name",
                    "Settings.Preset.0.Desc",
                    "-5 --set-ttl 5",
                    false),
                new PresetDefinition(
                    1,
                    "SuperonlineAlt1",
                    "Settings.Preset.1.Name",
                    "Settings.Preset.1.Desc",
                    "-5 --set-ttl 3",
                    false),
                new PresetDefinition(
                    2,
                    "SuperonlineAlt2",
                    "Settings.Preset.2.Name",
                    "Settings.Preset.2.Desc",
                    "-5",
                    false),
                new PresetDefinition(
                    3,
                    "TurkeyAggressive",
                    "Settings.Preset.3.Name",
                    "Settings.Preset.3.Desc",
                    "-9 --set-ttl 5",
                    false),
                new PresetDefinition(
                    4,
                    "Compatibility",
                    "Settings.Preset.4.Name",
                    "Settings.Preset.4.Desc",
                    "-1",
                    false),
                new PresetDefinition(
                    5,
                    "Custom",
                    "Settings.Preset.5.Name",
                    "Settings.Preset.5.Desc",
                    string.Empty,
                    true)
            });

        public static IList<PresetDefinition> All
        {
            get { return Presets; }
        }

        public static bool IsValidPresetIndex(int index)
        {
            return index >= MinPresetIndex && index <= MaxPresetIndex;
        }

        public static PresetDefinition GetByIndex(int index)
        {
            if (index < MinPresetIndex || index > MaxPresetIndex)
            {
                return Presets[0];
            }

            return Presets[index];
        }

        public static DnsResolverChoice ParseDnsResolver(string resolverName)
        {
            if (!string.IsNullOrEmpty(resolverName) &&
                string.Equals(resolverName.Trim(), ServiceConfig.DnsQuad9Name, StringComparison.OrdinalIgnoreCase))
            {
                return DnsResolverChoice.Quad9;
            }

            return DnsResolverChoice.Yandex;
        }

        public static string NormalizeDnsResolverName(string resolverName)
        {
            return ParseDnsResolver(resolverName) == DnsResolverChoice.Quad9
                ? ServiceConfig.DnsQuad9Name
                : ServiceConfig.DnsYandexName;
        }

        public static string GetDnsTemplate(DnsResolverChoice resolver)
        {
            return resolver == DnsResolverChoice.Quad9 ? Quad9DnsTemplate : YandexDnsTemplate;
        }

        public static string GetDnsTemplate(string resolverName)
        {
            return GetDnsTemplate(ParseDnsResolver(resolverName));
        }

        public static string ResolveArguments(int presetIndex, DnsResolverChoice resolver, string customArgs)
        {
            if (presetIndex == CustomPresetIndex)
            {
                return customArgs == null ? string.Empty : customArgs.Trim();
            }

            PresetDefinition preset = GetByIndex(presetIndex);
            string dnsTemplate = GetDnsTemplate(resolver);
            return preset.BaseFlags + " " + dnsTemplate;
        }

        public static string ResolveArguments(ServiceConfig config)
        {
            if (config == null)
            {
                return ResolveArguments(0, DnsResolverChoice.Yandex, string.Empty);
            }

            return ResolveArguments(config.PresetIndex, config.GetDnsResolverChoice(), config.CustomArgs);
        }
    }
}
