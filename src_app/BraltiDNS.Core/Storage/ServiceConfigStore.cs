using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Presets;
using BraltiDNS.Core.Validation;

namespace BraltiDNS.Core.Storage
{
    public sealed class ConfigLoadResult
    {
        public ConfigLoadResult(
            ServiceConfig config,
            bool wasRecovered,
            string corruptBackupPath,
            string warningMessage)
        {
            Config = config ?? ServiceConfig.CreateDefault();
            WasRecovered = wasRecovered;
            CorruptBackupPath = corruptBackupPath ?? string.Empty;
            WarningMessage = warningMessage ?? string.Empty;
        }

        public ServiceConfig Config { get; private set; }
        public bool WasRecovered { get; private set; }
        public string CorruptBackupPath { get; private set; }
        public string WarningMessage { get; private set; }
    }

    public sealed class ServiceConfigStore
    {
        private readonly string _configPath;

        public ServiceConfigStore()
            : this(GetDefaultConfigPath())
        {
        }

        public ServiceConfigStore(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath))
            {
                throw new ArgumentNullException("configPath");
            }

            _configPath = configPath;
        }

        public string ConfigPath
        {
            get { return _configPath; }
        }

        public static string GetDefaultConfigPath()
        {
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            return Path.Combine(
                Path.Combine(programData, BraltiConstants.ProgramDataSubDir),
                BraltiConstants.ServiceConfigFileName);
        }

        public ServiceConfig ReadReadOnly()
        {
            if (!File.Exists(_configPath))
            {
                return ServiceConfig.CreateDefault();
            }

            ServiceConfig parsed;
            string reason;
            if (TryReadAndValidate(_configPath, out parsed, out reason))
            {
                return parsed;
            }

            return ServiceConfig.CreateDefault();
        }

        public ConfigLoadResult LoadOrRecover()
        {
            if (!File.Exists(_configPath))
            {
                ServiceConfig defaults = ServiceConfig.CreateDefault();
                Save(defaults);
                return new ConfigLoadResult(defaults, false, string.Empty, string.Empty);
            }

            ServiceConfig loaded;
            string reason;
            if (TryReadAndValidate(_configPath, out loaded, out reason))
            {
                return new ConfigLoadResult(loaded, false, string.Empty, string.Empty);
            }

            string backupPath = BackupCorruptFile(_configPath);
            ServiceConfig recovered = ServiceConfig.CreateDefault();
            Save(recovered);
            return new ConfigLoadResult(recovered, true, backupPath, reason);
        }

        public void Save(ServiceConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }

            ServiceConfig normalized = ValidateForSave(config);
            string directory = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = _configPath + ".tmp";
            try
            {
                byte[] jsonBytes = SerializeConfig(normalized);
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(jsonBytes, 0, jsonBytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(_configPath))
                {
                    File.Replace(tempPath, _configPath, null);
                }
                else
                {
                    File.Move(tempPath, _configPath);
                }
            }
            catch
            {
                TryDeleteQuietly(tempPath);
                throw;
            }
        }

        public static ConfigLoadResult MigrateLegacyIni(string iniPath, string targetConfigPath)
        {
            if (string.IsNullOrWhiteSpace(targetConfigPath))
            {
                throw new ArgumentNullException("targetConfigPath");
            }

            ServiceConfigStore store = new ServiceConfigStore(targetConfigPath);
            if (string.IsNullOrWhiteSpace(iniPath) || !File.Exists(iniPath))
            {
                ServiceConfig defaults = ServiceConfig.CreateDefault();
                if (!File.Exists(targetConfigPath))
                {
                    store.Save(defaults);
                }

                return new ConfigLoadResult(
                    File.Exists(targetConfigPath) ? store.ReadReadOnly() : defaults,
                    false,
                    string.Empty,
                    string.Empty);
            }

            int presetIndex = -1;
            string rawArguments = string.Empty;
            bool inSettingsSection = false;
            bool sawAnySection = false;

            try
            {
                string[] lines = File.ReadAllLines(iniPath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == ';' || line[0] == '#')
                    {
                        continue;
                    }

                    if (line[0] == '[' && line[line.Length - 1] == ']')
                    {
                        sawAnySection = true;
                        string sectionName = line.Substring(1, line.Length - 2).Trim();
                        inSettingsSection = string.Equals(sectionName, "Settings", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }

                    if (sawAnySection && !inSettingsSection)
                    {
                        continue;
                    }

                    int eqIndex = line.IndexOf('=');
                    if (eqIndex <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, eqIndex).Trim();
                    string val = line.Substring(eqIndex + 1).Trim();

                    if (string.Equals(key, "PresetIndex", StringComparison.OrdinalIgnoreCase))
                    {
                        int parsed;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                        {
                            presetIndex = parsed;
                        }
                    }
                    else if (string.Equals(key, "Arguments", StringComparison.OrdinalIgnoreCase))
                    {
                        rawArguments = val;
                    }
                }
            }
            catch (IOException ex)
            {
                ServiceConfig fallback = ServiceConfig.CreateDefault();
                store.Save(fallback);
                return new ConfigLoadResult(fallback, true, string.Empty, ex.Message);
            }

            ServiceConfig migrated = ServiceConfig.CreateDefault();
            bool recovered = false;
            string warning = string.Empty;

            if (!PresetCatalog.IsValidPresetIndex(presetIndex))
            {
                migrated.PresetIndex = 0;
                migrated.CustomArgs = string.Empty;
                recovered = true;
                warning = "Legacy PresetIndex was missing or out of range; defaulted to Turkey Standard.";
            }
            else if (presetIndex == PresetCatalog.CustomPresetIndex)
            {
                // Nit:2 - Import Arguments ONLY when PresetIndex == 5, validated by ArgumentValidator.
                ArgumentValidationResult validation = ArgumentValidator.Validate(rawArguments);
                if (validation.IsValid)
                {
                    migrated.PresetIndex = PresetCatalog.CustomPresetIndex;
                    migrated.CustomArgs = validation.NormalizedArguments;
                }
                else
                {
                    migrated.PresetIndex = 0;
                    migrated.CustomArgs = string.Empty;
                    recovered = true;
                    warning = "Legacy custom arguments failed security validation (" + validation.ValidationKey + "); defaulted to Turkey Standard.";
                }
            }
            else
            {
                migrated.PresetIndex = presetIndex;
                migrated.CustomArgs = string.Empty;
            }

            store.Save(migrated);
            return new ConfigLoadResult(migrated, recovered, string.Empty, warning);
        }

        private static bool TryReadAndValidate(string path, out ServiceConfig config, out string failureReason)
        {
            config = null;
            failureReason = string.Empty;

            try
            {
                byte[] bytes;
                using (FileStream fs = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length == 0 || fs.Length > 65536)
                    {
                        failureReason = "Config file size is invalid.";
                        return false;
                    }

                    bytes = new byte[fs.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int chunk = fs.Read(bytes, read, bytes.Length - read);
                        if (chunk <= 0)
                        {
                            break;
                        }

                        read += chunk;
                    }
                }

                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ServiceConfig));
                ServiceConfig parsed;
                using (MemoryStream ms = new MemoryStream(bytes, false))
                {
                    parsed = serializer.ReadObject(ms) as ServiceConfig;
                }

                if (parsed == null)
                {
                    failureReason = "Parsed configuration was null.";
                    return false;
                }

                if (parsed.SchemaVersion != ServiceConfig.CurrentSchemaVersion)
                {
                    failureReason = "Unsupported schemaVersion.";
                    return false;
                }

                if (!PresetCatalog.IsValidPresetIndex(parsed.PresetIndex))
                {
                    failureReason = "PresetIndex out of range.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(parsed.DnsResolver) ||
                    (!string.Equals(parsed.DnsResolver.Trim(), ServiceConfig.DnsYandexName, StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(parsed.DnsResolver.Trim(), ServiceConfig.DnsQuad9Name, StringComparison.OrdinalIgnoreCase)))
                {
                    failureReason = "Unknown dnsResolver value.";
                    return false;
                }

                parsed.DnsResolver = PresetCatalog.NormalizeDnsResolverName(parsed.DnsResolver);
                parsed.CustomArgs = parsed.CustomArgs ?? string.Empty;

                if (parsed.PresetIndex == PresetCatalog.CustomPresetIndex)
                {
                    ArgumentValidationResult validation = ArgumentValidator.Validate(parsed.CustomArgs);
                    if (!validation.IsValid)
                    {
                        failureReason = "CustomArgs failed validation: " + validation.ValidationKey;
                        return false;
                    }

                    parsed.CustomArgs = validation.NormalizedArguments;
                }

                config = parsed;
                return true;
            }
            catch (Exception ex)
            {
                failureReason = ex.Message;
                return false;
            }
        }

        private static ServiceConfig ValidateForSave(ServiceConfig config)
        {
            if (!PresetCatalog.IsValidPresetIndex(config.PresetIndex))
            {
                throw new ArgumentOutOfRangeException("config", "PresetIndex must be between 0 and 5.");
            }

            ServiceConfig clean = new ServiceConfig();
            clean.SchemaVersion = ServiceConfig.CurrentSchemaVersion;
            clean.PresetIndex = config.PresetIndex;
            clean.DnsResolver = PresetCatalog.NormalizeDnsResolverName(config.DnsResolver);
            clean.CustomArgs = config.CustomArgs == null ? string.Empty : config.CustomArgs.Trim();

            if (clean.PresetIndex == PresetCatalog.CustomPresetIndex)
            {
                ArgumentValidationResult validation = ArgumentValidator.Validate(clean.CustomArgs);
                if (!validation.IsValid)
                {
                    throw new ArgumentException("Invalid custom arguments: " + validation.ValidationKey, "config");
                }

                clean.CustomArgs = validation.NormalizedArguments;
            }

            return clean;
        }

        private static byte[] SerializeConfig(ServiceConfig config)
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ServiceConfig));
            using (MemoryStream ms = new MemoryStream())
            {
                serializer.WriteObject(ms, config);
                return ms.ToArray();
            }
        }

        private static string BackupCorruptFile(string path)
        {
            string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            string backupPath = path + ".corrupt." + stamp;
            try
            {
                if (File.Exists(backupPath))
                {
                    backupPath = path + ".corrupt." + stamp + "." + Guid.NewGuid().ToString("N").Substring(0, 6);
                }

                File.Move(path, backupPath);
                return backupPath;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void TryDeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }
}
