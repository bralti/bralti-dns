using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using BraltiDNS.Core.Ipc;
using BraltiDNS.Core.Logging;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Presets;
using BraltiDNS.Core.Storage;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Core.Validation;

namespace BraltiDNS.Tests
{
    public static class CoreAndMigrationTests
    {
        public static void RunAll(Action<string, bool, string> record)
        {
            if (record == null)
            {
                throw new ArgumentNullException("record");
            }

            RunTest(record, "Core.PresetCatalog.AllPresetsAndDualDns", TestPresetCatalog);
            RunTest(record, "Core.ArgumentValidator.FuzzAndSecurityBoundaries", TestArgumentValidator);
            RunTest(record, "Core.ServiceConfigStore.FirstRunAndRecovery", TestServiceConfigStore);
            RunTest(record, "Core.ServiceConfigStore.MigrateLegacyIni", TestMigrateLegacyIni);
            RunTest(record, "Core.UiPrefsStore.LocaleDefaultsAndRoundTrip", TestUiPrefsStore);
            RunTest(record, "Core.BoundedLogBuffer.LineAndByteCaps", TestBoundedLogBuffer);
            RunTest(record, "Core.ErrorCodeMapper.Win32AndStdoutPatterns", TestErrorCodeMapper);
            RunTest(record, "Core.Security.ServiceSddlAndPipeAcl", TestSecurityContracts);
        }

        private static void RunTest(Action<string, bool, string> record, string name, Action body)
        {
            try
            {
                body();
                record(name, true, "OK");
            }
            catch (Exception ex)
            {
                record(name, false, ex.Message);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} (expected: '{1}', actual: '{2}')",
                        message,
                        expected,
                        actual));
            }
        }

        private static string CreateTempDir()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "BraltiDNS_CoreTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteDirQuietly(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private static void TestPresetCatalog()
        {
            AssertEqual(6, PresetCatalog.All.Count, "PresetCatalog must expose 6 presets (0..5)");
            AssertEqual("TurkeyStandard", PresetCatalog.GetByIndex(0).Key, "Preset 0 key");
            AssertEqual("SuperonlineAlt1", PresetCatalog.GetByIndex(1).Key, "Preset 1 key");
            AssertEqual("SuperonlineAlt2", PresetCatalog.GetByIndex(2).Key, "Preset 2 key");
            AssertEqual("TurkeyAggressive", PresetCatalog.GetByIndex(3).Key, "Preset 3 key");
            AssertEqual("Compatibility", PresetCatalog.GetByIndex(4).Key, "Preset 4 key");
            AssertEqual("Custom", PresetCatalog.GetByIndex(5).Key, "Preset 5 key");
            AssertTrue(PresetCatalog.GetByIndex(5).IsCustom, "Preset 5 must be custom");

            AssertEqual("-5 --set-ttl 5", PresetCatalog.GetByIndex(0).BaseFlags, "Preset 0 flags");
            AssertEqual("-5 --set-ttl 3", PresetCatalog.GetByIndex(1).BaseFlags, "Preset 1 flags must include -5 --set-ttl 3");
            AssertEqual("-5", PresetCatalog.GetByIndex(2).BaseFlags, "Preset 2 flags");
            AssertEqual("-9 --set-ttl 5", PresetCatalog.GetByIndex(3).BaseFlags, "Preset 3 flags must include -9 --set-ttl 5");
            AssertEqual("-1", PresetCatalog.GetByIndex(4).BaseFlags, "Preset 4 flags");

            for (int i = 0; i <= 4; i++)
            {
                string yandexArgs = PresetCatalog.ResolveArguments(i, DnsResolverChoice.Yandex, string.Empty);
                AssertTrue(
                    yandexArgs.StartsWith(PresetCatalog.GetByIndex(i).BaseFlags + " ", StringComparison.Ordinal),
                    "Preset " + i + " Yandex base flags prefix");
                AssertTrue(
                    yandexArgs.IndexOf("--dns-addr 77.88.8.8 --dns-port 1253", StringComparison.Ordinal) >= 0,
                    "Preset " + i + " Yandex IPv4 DNS");
                AssertTrue(
                    yandexArgs.IndexOf("--dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253", StringComparison.Ordinal) >= 0,
                    "Preset " + i + " Yandex IPv6 DNS");
                AssertTrue(
                    ArgumentValidator.Validate(yandexArgs).IsValid,
                    "Preset " + i + " Yandex args must satisfy ArgumentValidator");

                string quad9Args = PresetCatalog.ResolveArguments(i, DnsResolverChoice.Quad9, string.Empty);
                AssertTrue(
                    quad9Args.StartsWith(PresetCatalog.GetByIndex(i).BaseFlags + " ", StringComparison.Ordinal),
                    "Preset " + i + " Quad9 base flags prefix");
                AssertTrue(
                    quad9Args.IndexOf("--dns-addr 9.9.9.9 --dns-port 9953", StringComparison.Ordinal) >= 0,
                    "Preset " + i + " Quad9 IPv4 DNS");
                AssertTrue(
                    quad9Args.IndexOf("--dnsv6-addr 2620:fe::fe --dnsv6-port 9953", StringComparison.Ordinal) >= 0,
                    "Preset " + i + " Quad9 IPv6 DNS");
                AssertTrue(
                    ArgumentValidator.Validate(quad9Args).IsValid,
                    "Preset " + i + " Quad9 args must satisfy ArgumentValidator");
            }

            string customResolved = PresetCatalog.ResolveArguments(5, DnsResolverChoice.Quad9, "  -5 --set-ttl 4  ");
            AssertEqual("-5 --set-ttl 4", customResolved, "Custom preset must not auto-append DNS flags");

            AssertEqual(0, PresetCatalog.GetByIndex(-1).Index, "Negative preset index must fall back to 0");
            AssertEqual(0, PresetCatalog.GetByIndex(99).Index, "Out-of-range preset index must fall back to 0");
            AssertEqual(DnsResolverChoice.Quad9, PresetCatalog.ParseDnsResolver(" quad9 "), "Parse quad9");
            AssertEqual(DnsResolverChoice.Yandex, PresetCatalog.ParseDnsResolver("unknown"), "Parse fallback to Yandex");
        }

        private static void AssertInvalidKey(string input, string expectedKey, string label)
        {
            ArgumentValidationResult result = ArgumentValidator.Validate(input);
            AssertTrue(!result.IsValid, "Expected rejection for " + label + " (" + input + ")");
            AssertEqual(expectedKey, result.ValidationKey, "ValidationKey mismatch for " + label);
        }

        private static void TestArgumentValidator()
        {
            // Empty
            AssertInvalidKey(null, ArgumentValidator.ValEmpty, "null");
            AssertInvalidKey("", ArgumentValidator.ValEmpty, "empty string");
            AssertInvalidKey("   \t  ", ArgumentValidator.ValEmpty, "tab whitespace only");
            AssertInvalidKey("    ", ArgumentValidator.ValEmpty, "spaces");

            // Unbalanced quotes
            AssertInvalidKey("-5 \"unclosed", ArgumentValidator.ValQuotes, "unclosed double quote");
            AssertInvalidKey("-5 'unclosed", ArgumentValidator.ValQuotes, "unclosed single quote");

            // Shell metacharacters & control bytes
            AssertInvalidKey("-5\t-p", ArgumentValidator.ValUnsafeChars, "embedded tab control char");
            AssertInvalidKey("-5 ; calc", ArgumentValidator.ValUnsafeChars, "semicolon");
            AssertInvalidKey("-5 & whoami", ArgumentValidator.ValUnsafeChars, "ampersand");
            AssertInvalidKey("-5 | cmd", ArgumentValidator.ValUnsafeChars, "pipe");
            AssertInvalidKey("-5 > out.txt", ArgumentValidator.ValUnsafeChars, "redirect out");
            AssertInvalidKey("-5 < in.txt", ArgumentValidator.ValUnsafeChars, "redirect in");
            AssertInvalidKey("-5 `id`", ArgumentValidator.ValUnsafeChars, "backtick");
            AssertInvalidKey("-5 $PATH", ArgumentValidator.ValUnsafeChars, "dollar");
            AssertInvalidKey("-5 %COMSPEC%", ArgumentValidator.ValUnsafeChars, "percent");
            AssertInvalidKey("-5 ^", ArgumentValidator.ValUnsafeChars, "caret");
            AssertInvalidKey("-5 !", ArgumentValidator.ValUnsafeChars, "bang");
            AssertInvalidKey("-5 (1)", ArgumentValidator.ValUnsafeChars, "parens");
            AssertInvalidKey("-5\ncalc", ArgumentValidator.ValUnsafeChars, "newline");

            // Restricted file-reading flags / prefixes / path separators
            AssertInvalidKey("--blacklist file.txt", ArgumentValidator.ValRestrictedFlag, "--blacklist");
            AssertInvalidKey("--blacklist=file.txt", ArgumentValidator.ValRestrictedFlag, "--blacklist=");
            AssertInvalidKey("--bl file.txt", ArgumentValidator.ValRestrictedFlag, "--bl prefix");
            AssertInvalidKey("--black=file.txt", ArgumentValidator.ValRestrictedFlag, "--black=");
            AssertInvalidKey("-b file.txt", ArgumentValidator.ValRestrictedFlag, "-b flag");
            AssertInvalidKey("-bfile.txt", ArgumentValidator.ValRestrictedFlag, "-b attached");
            AssertInvalidKey("-5 C:\\Windows\\hosts", ArgumentValidator.ValRestrictedFlag, "backslash path");
            AssertInvalidKey("-5 /etc/passwd", ArgumentValidator.ValRestrictedFlag, "forward slash path");
            AssertInvalidKey("-5 --fake-with-sni host.com:443", ArgumentValidator.ValRestrictedFlag, "non-IPv6 colon");

            // Invalid args, prefixes, debug-exit, bounds, fake caps, semantic checks
            AssertInvalidKey("--debug-exit", ArgumentValidator.ValInvalidArgs, "--debug-exit");
            AssertInvalidKey("--debug-exit=1", ArgumentValidator.ValInvalidArgs, "--debug-exit=1");
            AssertInvalidKey("--unknown-flag", ArgumentValidator.ValInvalidArgs, "unknown flag");
            AssertInvalidKey("--po 80", ArgumentValidator.ValInvalidArgs, "prefix --po");
            AssertInvalidKey("--dns-ad 1.1.1.1", ArgumentValidator.ValInvalidArgs, "prefix --dns-ad");
            AssertInvalidKey("--nat", ArgumentValidator.ValInvalidArgs, "prefix --nat");
            AssertInvalidKey("-5 positional", ArgumentValidator.ValInvalidArgs, "positional arg");

            // Length boundary: 512 valid vs 513 invalid
            string exact512 = "-5 --fake-from-hex " + new string('a', 460) + " --fake-with-sni " + new string('b', 16);
            AssertEqual(512, exact512.Length, "Test setup exact 512 chars");
            AssertTrue(ArgumentValidator.Validate(exact512).IsValid, "Exact 512 chars must be valid");
            AssertInvalidKey(exact512 + "b", ArgumentValidator.ValInvalidArgs, "513 chars exceeds cap");

            // Token count boundary: 32 valid vs 33 invalid
            StringBuilder sb32 = new StringBuilder("-5");
            for (int i = 0; i < 31; i++)
            {
                sb32.Append(" -p");
            }
            AssertTrue(ArgumentValidator.Validate(sb32.ToString()).IsValid, "32 tokens must be valid");
            AssertInvalidKey(sb32.ToString() + " -p", ArgumentValidator.ValInvalidArgs, "33 tokens exceeds cap");

            // --fake-from-hex length & hex validation
            AssertInvalidKey("--fake-from-hex " + new string('a', 462), ArgumentValidator.ValInvalidArgs, "fake hex > 460");
            AssertInvalidKey("--fake-from-hex abc", ArgumentValidator.ValInvalidArgs, "odd hex length");
            AssertInvalidKey("--fake-from-hex zzzz", ArgumentValidator.ValInvalidArgs, "non-hex chars");

            // Cumulative fake slot cap <= 30
            AssertInvalidKey("--fake-gen 31", ArgumentValidator.ValInvalidArgs, "--fake-gen 31");
            AssertInvalidKey(
                "--fake-gen 29 --fake-with-sni a.com --fake-with-sni b.com",
                ArgumentValidator.ValInvalidArgs,
                "29 + 1 + 1 = 31 fake slots");
            AssertInvalidKey(
                "--fake-gen 28 --fake-with-sni a.com --fake-from-hex abcd --fake-from-hex ef01",
                ArgumentValidator.ValInvalidArgs,
                "28 + 1 + 2 = 31 fake slots");
            AssertTrue(
                ArgumentValidator.Validate("--fake-gen 28 --fake-with-sni a.com --fake-from-hex abcd").IsValid,
                "28 + 1 + 1 = 30 fake slots must be valid");

            // Duplicate DNS & port prerequisites
            AssertInvalidKey("-5 --dns-addr 1.1.1.1 --dns-addr 8.8.8.8", ArgumentValidator.ValInvalidArgs, "dup dns-addr");
            AssertInvalidKey("-5 --dnsv6-addr 2620:fe::fe --dnsv6-addr ::1", ArgumentValidator.ValInvalidArgs, "dup dnsv6-addr");
            AssertInvalidKey("-5 --dns-port 1253", ArgumentValidator.ValInvalidArgs, "--dns-port without --dns-addr");
            AssertInvalidKey("-5 --dnsv6-port 1253", ArgumentValidator.ValInvalidArgs, "--dnsv6-port without --dnsv6-addr");

            // Fragmentation prerequisite (src/goodbyedpi.c:1136)
            AssertInvalidKey("-4 --native-frag", ArgumentValidator.ValInvalidArgs, "--native-frag without frag size");
            AssertInvalidKey("--reverse-frag", ArgumentValidator.ValInvalidArgs, "--reverse-frag without frag size");
            AssertInvalidKey("-k 100", ArgumentValidator.ValInvalidArgs, "-k without frag size");
            AssertInvalidKey("-n", ArgumentValidator.ValInvalidArgs, "-n without frag size");
            AssertTrue(ArgumentValidator.Validate("-5 --native-frag").IsValid, "-5 with --native-frag");
            AssertTrue(ArgumentValidator.Validate("-1 --reverse-frag").IsValid, "-1 with --reverse-frag");
            AssertTrue(ArgumentValidator.Validate("-f 2 -k 10").IsValid, "-f with -k");
            AssertTrue(ArgumentValidator.Validate("-e 40 -n").IsValid, "-e with -n");

            // Numeric & address bounds
            AssertInvalidKey("-5 --port 0", ArgumentValidator.ValInvalidArgs, "--port 0");
            AssertInvalidKey("-5 --port 65536", ArgumentValidator.ValInvalidArgs, "--port 65536");
            AssertInvalidKey("-5 --set-ttl 0", ArgumentValidator.ValInvalidArgs, "--set-ttl 0");
            AssertInvalidKey("-5 --set-ttl 256", ArgumentValidator.ValInvalidArgs, "--set-ttl 256");
            AssertInvalidKey("-5 --fake-resend 101", ArgumentValidator.ValInvalidArgs, "--fake-resend 101");
            AssertInvalidKey("-5 --auto-ttl 0-1-2", ArgumentValidator.ValInvalidArgs, "--auto-ttl 0-1-2");
            AssertInvalidKey("-5 --dns-addr 01.1.1.1", ArgumentValidator.ValInvalidArgs, "leading zero IPv4");
            AssertInvalidKey("-5 --dnsv6-addr [::1]", ArgumentValidator.ValInvalidArgs, "bracketed IPv6");

            // Complex valid custom args
            string validComplex =
                " -5 --set-ttl 5 --auto-ttl=1-4-60 --max-payload=1200 " +
                "--dns-addr 77.88.8.8 --dns-port 1253 --dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253 " +
                "--fake-gen 2 --fake-with-sni www.microsoft.com --fake-resend 3 ";
            ArgumentValidationResult okResult = ArgumentValidator.Validate(validComplex);
            AssertTrue(okResult.IsValid, "Complex valid args must pass");
            AssertTrue(okResult.NormalizedArguments.IndexOf("--auto-ttl 1-4-60", StringComparison.Ordinal) >= 0, "Normalized inline auto-ttl");
            AssertTrue(okResult.NormalizedArguments.IndexOf("--max-payload 1200", StringComparison.Ordinal) >= 0, "Normalized inline max-payload");
        }

        private static void TestServiceConfigStore()
        {
            string tempDir = CreateTempDir();
            try
            {
                string cfgPath = Path.Combine(tempDir, "nested", "service_config.json");
                ServiceConfigStore store = new ServiceConfigStore(cfgPath);

                // ReadReadOnly on missing file returns default without creating file
                ServiceConfig missingRead = store.ReadReadOnly();
                AssertEqual(0, missingRead.PresetIndex, "Missing ReadReadOnly PresetIndex");
                AssertEqual(ServiceConfig.DnsYandexName, missingRead.DnsResolver, "Missing ReadReadOnly DnsResolver");
                AssertTrue(!File.Exists(cfgPath), "ReadReadOnly must not create file");

                // First-run atomic Save without pre-existing destination (Nit:1)
                ServiceConfig initial = new ServiceConfig();
                initial.PresetIndex = 5;
                initial.DnsResolver = ServiceConfig.DnsQuad9Name;
                initial.CustomArgs = " -5 --set-ttl 4 ";
                store.Save(initial);
                AssertTrue(File.Exists(cfgPath), "First-run Save must create config file via Move");
                AssertTrue(!File.Exists(cfgPath + ".tmp"), "No leftover .tmp after first-run Save");

                // Second Save exercises File.Replace path
                ServiceConfig updated = new ServiceConfig();
                updated.PresetIndex = 3;
                updated.DnsResolver = ServiceConfig.DnsQuad9Name;
                updated.CustomArgs = string.Empty;
                store.Save(updated);
                AssertTrue(!File.Exists(cfgPath + ".tmp"), "No leftover .tmp after overwrite Save");

                ServiceConfig readBack = store.ReadReadOnly();
                AssertEqual(3, readBack.PresetIndex, "ReadReadOnly PresetIndex after overwrite");
                AssertEqual(ServiceConfig.DnsQuad9Name, readBack.DnsResolver, "ReadReadOnly DnsResolver after overwrite");

                // Corrupt JSON triggers backup + recovery
                File.WriteAllText(cfgPath, "{corrupt json!!!", Encoding.UTF8);
                ServiceConfig corruptReadOnly = store.ReadReadOnly();
                AssertEqual(0, corruptReadOnly.PresetIndex, "Corrupt ReadReadOnly fallback preset");

                ConfigLoadResult recovered = store.LoadOrRecover();
                AssertTrue(recovered.WasRecovered, "LoadOrRecover must flag WasRecovered on corrupt JSON");
                AssertTrue(
                    !string.IsNullOrEmpty(recovered.CorruptBackupPath) && File.Exists(recovered.CorruptBackupPath),
                    "Corrupt backup file must exist");
                AssertEqual(0, recovered.Config.PresetIndex, "Recovered PresetIndex");
                AssertEqual(ServiceConfig.DnsYandexName, recovered.Config.DnsResolver, "Recovered DnsResolver");

                // Invalid customArgs in preset 5 triggers recovery too
                File.WriteAllText(
                    cfgPath,
                    "{\"schemaVersion\":1,\"presetIndex\":5,\"dnsResolver\":\"Yandex\",\"customArgs\":\"--blacklist C:\\\\x\"}",
                    Encoding.UTF8);
                ConfigLoadResult tampered = store.LoadOrRecover();
                AssertTrue(tampered.WasRecovered, "Tampered preset 5 customArgs must trigger recovery");
                AssertEqual(0, tampered.Config.PresetIndex, "Recovered PresetIndex after tampered customArgs");
            }
            finally
            {
                DeleteDirQuietly(tempDir);
            }
        }

        private static void TestMigrateLegacyIni()
        {
            string tempDir = CreateTempDir();
            try
            {
                // Case 1: PresetIndex=1 -> imports preset 1 and IGNORES Arguments (Nit:2)
                string ini1 = Path.Combine(tempDir, "legacy1.ini");
                string dst1 = Path.Combine(tempDir, "out1", "service_config.json");
                File.WriteAllText(
                    ini1,
                    "[Settings]\r\nPresetIndex=1\r\nArguments=-5 --blacklist evil.txt\r\n",
                    Encoding.UTF8);
                ConfigLoadResult res1 = ServiceConfigStore.MigrateLegacyIni(ini1, dst1);
                AssertTrue(!res1.WasRecovered, "Preset 1 migration should succeed cleanly");
                AssertEqual(1, res1.Config.PresetIndex, "Migrated PresetIndex 1");
                AssertEqual(string.Empty, res1.Config.CustomArgs, "Non-custom preset must ignore Arguments");
                AssertTrue(File.Exists(ini1), "Original .ini must remain untouched");

                // Case 2: PresetIndex=5 with valid Arguments -> imports normalized custom args
                string ini5Valid = Path.Combine(tempDir, "legacy5_ok.ini");
                string dst5Valid = Path.Combine(tempDir, "out2", "service_config.json");
                File.WriteAllText(
                    ini5Valid,
                    "[Settings]\r\nPresetIndex=5\r\nArguments= -5  --set-ttl 4 --dns-addr 9.9.9.9 --dns-port 9953 \r\n",
                    Encoding.UTF8);
                ConfigLoadResult res2 = ServiceConfigStore.MigrateLegacyIni(ini5Valid, dst5Valid);
                AssertTrue(!res2.WasRecovered, "Valid Preset 5 migration should not flag recovery");
                AssertEqual(5, res2.Config.PresetIndex, "Migrated PresetIndex 5");
                AssertEqual(
                    "-5 --set-ttl 4 --dns-addr 9.9.9.9 --dns-port 9953",
                    res2.Config.CustomArgs,
                    "Normalized custom args imported");

                // Case 3: PresetIndex=5 with malicious/invalid Arguments -> rejected & falls back to 0
                string ini5Bad = Path.Combine(tempDir, "legacy5_bad.ini");
                string dst5Bad = Path.Combine(tempDir, "out3", "service_config.json");
                File.WriteAllText(
                    ini5Bad,
                    "[Settings]\r\nPresetIndex=5\r\nArguments=-5 --blacklist C:\\Windows\\System32\\config\\SAM\r\n",
                    Encoding.UTF8);
                ConfigLoadResult res3 = ServiceConfigStore.MigrateLegacyIni(ini5Bad, dst5Bad);
                AssertTrue(res3.WasRecovered, "Invalid Preset 5 args must trigger fallback");
                AssertEqual(0, res3.Config.PresetIndex, "Fallback PresetIndex 0");
                AssertEqual(string.Empty, res3.Config.CustomArgs, "Rejected custom args cleared");

                // Case 4: PresetIndex=5 exceeding fake-gen slot cap -> rejected & falls back to 0
                string ini5Slots = Path.Combine(tempDir, "legacy5_slots.ini");
                string dst5Slots = Path.Combine(tempDir, "out4", "service_config.json");
                File.WriteAllText(
                    ini5Slots,
                    "[Settings]\r\nPresetIndex=5\r\nArguments=--fake-gen 31\r\n",
                    Encoding.UTF8);
                ConfigLoadResult res4 = ServiceConfigStore.MigrateLegacyIni(ini5Slots, dst5Slots);
                AssertTrue(res4.WasRecovered, "Slot-overflow Preset 5 args must trigger fallback");
                AssertEqual(0, res4.Config.PresetIndex, "Fallback PresetIndex 0 on slot overflow");

                // Case 5: Out-of-range PresetIndex -> falls back to 0
                string iniBadIdx = Path.Combine(tempDir, "legacy_badidx.ini");
                string dstBadIdx = Path.Combine(tempDir, "out5", "service_config.json");
                File.WriteAllText(iniBadIdx, "[Settings]\r\nPresetIndex=99\r\nArguments=-5\r\n", Encoding.UTF8);
                ConfigLoadResult res5 = ServiceConfigStore.MigrateLegacyIni(iniBadIdx, dstBadIdx);
                AssertTrue(res5.WasRecovered, "Out-of-range PresetIndex must trigger fallback");
                AssertEqual(0, res5.Config.PresetIndex, "Fallback PresetIndex 0");
            }
            finally
            {
                DeleteDirQuietly(tempDir);
            }
        }

        private static void TestUiPrefsStore()
        {
            string tempDir = CreateTempDir();
            CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;
            try
            {
                string prefsPath = Path.Combine(tempDir, "ui_prefs.json");
                UiPrefsStore store = new UiPrefsStore(prefsPath);

                // Explicit ISO language defaults
                AssertEqual("ar", store.Load("ar").Language, "OS language 'ar' defaults to Arabic");
                AssertEqual("en", store.Load("en").Language, "OS language 'en' defaults to English");
                AssertEqual("en", store.Load("tr").Language, "Non-ar language defaults to English");

                // Live CurrentUICulture detection (ar-SA -> ar, en-US -> en)
                Thread.CurrentThread.CurrentUICulture = new CultureInfo("ar-SA");
                AssertEqual("ar", store.Load().Language, "CurrentUICulture ar-SA resolves to ar");

                Thread.CurrentThread.CurrentUICulture = new CultureInfo("en-US");
                AssertEqual("en", store.Load().Language, "CurrentUICulture en-US resolves to en");

                // First-run Save + overwrite Save round-trip
                UiPreferences prefs = new UiPreferences();
                prefs.Language = "ar";
                prefs.AdvancedExpanded = true;
                prefs.HasShownTrayNotice = true;
                store.Save(prefs);
                AssertTrue(!File.Exists(prefsPath + ".tmp"), "No leftover .tmp after first UiPrefs Save");

                prefs.Language = "en";
                store.Save(prefs);
                AssertTrue(!File.Exists(prefsPath + ".tmp"), "No leftover .tmp after overwrite UiPrefs Save");

                UiPreferences loaded = store.Load("ar");
                AssertEqual("en", loaded.Language, "Saved language overrides OS default");
                AssertTrue(loaded.AdvancedExpanded, "Saved AdvancedExpanded");
                AssertTrue(loaded.HasShownTrayNotice, "Saved HasShownTrayNotice");

                // Corrupt file gracefully falls back
                File.WriteAllText(prefsPath, "not-json", Encoding.UTF8);
                AssertEqual("ar", store.Load("ar").Language, "Corrupt ui_prefs falls back to OS locale");
            }
            finally
            {
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
                DeleteDirQuietly(tempDir);
            }
        }

        private static void TestBoundedLogBuffer()
        {
            BoundedLogBuffer defaultBuf = new BoundedLogBuffer();
            AssertEqual(1000, defaultBuf.MaxLines, "Default max lines must be 1000");
            AssertEqual(1048576, defaultBuf.MaxBytes, "Default max bytes must be 1 MB");

            // Append 1250 lines -> capped at 1000 newest lines
            for (int i = 1; i <= 1250; i++)
            {
                defaultBuf.Append("line-" + i.ToString(CultureInfo.InvariantCulture));
            }
            AssertEqual(1000, defaultBuf.Count, "Count capped at 1000");

            LogBatch all = defaultBuf.GetAll();
            AssertEqual(1000, all.Entries.Count, "GetAll count");
            AssertEqual("line-251", all.Entries[0].Text, "Oldest retained line must be 251");
            AssertEqual("line-1250", all.Entries[999].Text, "Newest retained line must be 1250");

            LogBatch delta = defaultBuf.GetSince(1245);
            AssertEqual(5, delta.Entries.Count, "Delta count since 1245");
            AssertEqual("line-1246", delta.Entries[0].Text, "First delta entry");

            defaultBuf.Clear();
            AssertEqual(0, defaultBuf.Count, "Clear resets count");
            AssertEqual(0, defaultBuf.TotalBytes, "Clear resets total bytes");

            // 1 MB byte cap enforcement
            BoundedLogBuffer byteBuf = new BoundedLogBuffer();
            string chunk100Kb = new string('x', 100000);
            for (int i = 0; i < 15; i++)
            {
                byteBuf.Append(chunk100Kb);
            }
            AssertTrue(byteBuf.TotalBytes <= 1048576, "TotalBytes must stay <= 1 MB");
            AssertEqual(10, byteBuf.Count, "15x100KB lines must evict down to 10 lines");

            // Multi-byte UTF-8 single-line truncation within small byte cap
            BoundedLogBuffer smallBuf = new BoundedLogBuffer(10, 16);
            smallBuf.Append("مرحبا بالعالم العربي");
            AssertTrue(smallBuf.TotalBytes <= 16, "Single oversized UTF-8 line truncated to <= 16 bytes");
            AssertEqual(1, smallBuf.Count, "Single truncated entry retained");
        }

        private static void TestErrorCodeMapper()
        {
            AssertEqual(BraltiErrorCode.ERR_DRIVER_MISSING, ErrorCodeMapper.FromWin32Error(2), "Win32 2");
            AssertEqual(BraltiErrorCode.ERR_DRIVER_SIGNATURE, ErrorCodeMapper.FromWin32Error(577), "Win32 577");
            AssertEqual(BraltiErrorCode.ERR_DRIVER_INCOMPATIBLE, ErrorCodeMapper.FromWin32Error(654), "Win32 654");
            AssertEqual(BraltiErrorCode.ERR_SERVICE_MARKED_FOR_DELETE, ErrorCodeMapper.FromWin32Error(1072), "Win32 1072");
            AssertEqual(BraltiErrorCode.ERR_UAC_DENIED, ErrorCodeMapper.FromWin32Error(1223), "Win32 1223");
            AssertEqual(BraltiErrorCode.ERR_DRIVER_BLOCKED_AV, ErrorCodeMapper.FromWin32Error(1275), "Win32 1275");
            AssertEqual(BraltiErrorCode.ERR_BFE_DISABLED, ErrorCodeMapper.FromWin32Error(1753), "Win32 1753");
            AssertEqual(BraltiErrorCode.ERR_UNKNOWN, ErrorCodeMapper.FromWin32Error(99999), "Win32 unknown");

            AssertTrue(
                ErrorCodeMapper.IsFilterActivatedLine("Filter activated, GoodbyeDPI is now running!"),
                "Filter activated detection");
            AssertTrue(
                !ErrorCodeMapper.IsFilterActivatedLine("GoodbyeDPI v0.2.3rc3"),
                "Banner should not match filter activated");

            BraltiErrorCode code;
            int nativeCode;

            AssertTrue(
                ErrorCodeMapper.TryParseEngineErrorLine("Error opening filter: 1275 Access denied", out code, out nativeCode),
                "Parse error opening filter 1275");
            AssertEqual(BraltiErrorCode.ERR_DRIVER_BLOCKED_AV, code, "Mapped 1275");
            AssertEqual(1275, nativeCode, "Native code 1275");

            AssertTrue(
                ErrorCodeMapper.TryParseEngineErrorLine("Error opening filter: 1753 Endpoint", out code, out nativeCode),
                "Parse error opening filter 1753");
            AssertEqual(BraltiErrorCode.ERR_BFE_DISABLED, code, "Mapped 1753");
            AssertEqual(1753, nativeCode, "Native code 1753");

            AssertTrue(
                ErrorCodeMapper.TryParseEngineErrorLine("ERROR: Unknown argument", out code, out nativeCode),
                "Parse ERROR: line");
            AssertEqual(BraltiErrorCode.ERR_INVALID_ARGS, code, "Mapped ERROR:");

            AssertTrue(
                ErrorCodeMapper.TryParseEngineErrorLine("DNS port parameter error!", out code, out nativeCode),
                "Parse parameter error");
            AssertEqual(BraltiErrorCode.ERR_INVALID_ARGS, code, "Mapped parameter error");

            AssertTrue(
                ErrorCodeMapper.TryParseEngineErrorLine("Usage: goodbyedpi.exe [OPTION...]", out code, out nativeCode),
                "Parse Usage line");
            AssertEqual(BraltiErrorCode.ERR_INVALID_ARGS, code, "Mapped Usage line");

            AssertTrue(ErrorCodeMapper.IsFatalNonRecoverable(BraltiErrorCode.ERR_DRIVER_BLOCKED_AV), "1275 fatal");
            AssertTrue(ErrorCodeMapper.IsFatalNonRecoverable(BraltiErrorCode.ERR_INVALID_ARGS), "Invalid args fatal");
            AssertTrue(!ErrorCodeMapper.IsFatalNonRecoverable(BraltiErrorCode.ERR_STARTUP_TIMEOUT), "Timeout not static-fatal");
            AssertEqual(BraltiErrorCode.ERR_BFE_DISABLED, ErrorCodeMapper.ParseErrorKey("ERR_BFE_DISABLED"), "ParseErrorKey");
        }

        private static void TestSecurityContracts()
        {
            const string expectedSddl =
                "D:(A;;CCDCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCRPWPLO;;;IU)";
            AssertEqual(expectedSddl, IpcSecurityHelper.ServiceSddl, "Least-privilege service SDDL must match contract");

            PipeSecurity pipeSecurity = IpcSecurityHelper.CreatePipeSecurity();
            AuthorizationRuleCollection rules = pipeSecurity.GetAccessRules(true, true, typeof(SecurityIdentifier));
            SecurityIdentifier everyoneSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
            SecurityIdentifier networkSid = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);
            SecurityIdentifier interactiveSid = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);

            bool foundInteractive = false;
            foreach (AuthorizationRule rule in rules)
            {
                PipeAccessRule pipeRule = rule as PipeAccessRule;
                if (pipeRule == null)
                {
                    continue;
                }

                AssertTrue(!pipeRule.IdentityReference.Equals(everyoneSid), "PipeSecurity must not grant Everyone");
                AssertTrue(!pipeRule.IdentityReference.Equals(networkSid), "PipeSecurity must not grant NetworkSid");
                if (pipeRule.IdentityReference.Equals(interactiveSid))
                {
                    foundInteractive = true;
                    AssertTrue(
                        (pipeRule.PipeAccessRights & PipeAccessRights.FullControl) != PipeAccessRights.FullControl,
                        "InteractiveSid must not receive FullControl on pipe");
                }
            }

            AssertTrue(foundInteractive, "PipeSecurity must grant InteractiveSid scoped access");
        }
    }
}
