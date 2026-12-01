using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using BraltiDNS.Core.Models;

namespace BraltiDNS.Core.Storage
{
    public sealed class UiPrefsStore
    {
        private readonly string _prefsPath;

        public UiPrefsStore()
            : this(GetDefaultPrefsPath())
        {
        }

        public UiPrefsStore(string prefsPath)
        {
            if (string.IsNullOrWhiteSpace(prefsPath))
            {
                throw new ArgumentNullException("prefsPath");
            }

            _prefsPath = prefsPath;
        }

        public string PrefsPath
        {
            get { return _prefsPath; }
        }

        public static string GetDefaultPrefsPath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(
                Path.Combine(localAppData, BraltiConstants.LocalAppDataSubDir),
                BraltiConstants.UiPrefsFileName);
        }

        public UiPreferences Load()
        {
            return Load(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        }

        public UiPreferences Load(string osTwoLetterIsoLanguageName)
        {
            if (!File.Exists(_prefsPath))
            {
                return UiPreferences.CreateDefault(osTwoLetterIsoLanguageName);
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(_prefsPath);
                if (bytes.Length == 0 || bytes.Length > 65536)
                {
                    return UiPreferences.CreateDefault(osTwoLetterIsoLanguageName);
                }

                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(UiPreferences));
                UiPreferences parsed;
                using (MemoryStream ms = new MemoryStream(bytes, false))
                {
                    parsed = serializer.ReadObject(ms) as UiPreferences;
                }

                if (parsed == null || parsed.SchemaVersion != UiPreferences.CurrentSchemaVersion)
                {
                    return UiPreferences.CreateDefault(osTwoLetterIsoLanguageName);
                }

                parsed.Language = UiPreferences.NormalizeLanguage(parsed.Language);
                return parsed;
            }
            catch
            {
                return UiPreferences.CreateDefault(osTwoLetterIsoLanguageName);
            }
        }

        public void Save(UiPreferences prefs)
        {
            if (prefs == null)
            {
                throw new ArgumentNullException("prefs");
            }

            UiPreferences clean = new UiPreferences();
            clean.SchemaVersion = UiPreferences.CurrentSchemaVersion;
            clean.Language = UiPreferences.NormalizeLanguage(prefs.Language);
            clean.AdvancedExpanded = prefs.AdvancedExpanded;
            clean.HasShownTrayNotice = prefs.HasShownTrayNotice;

            string directory = Path.GetDirectoryName(_prefsPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = _prefsPath + ".tmp";
            try
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(UiPreferences));
                byte[] jsonBytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    serializer.WriteObject(ms, clean);
                    jsonBytes = ms.ToArray();
                }

                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(jsonBytes, 0, jsonBytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(_prefsPath))
                {
                    File.Replace(tempPath, _prefsPath, null);
                }
                else
                {
                    File.Move(tempPath, _prefsPath);
                }
            }
            catch
            {
                TryDeleteQuietly(tempPath);
                throw;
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
