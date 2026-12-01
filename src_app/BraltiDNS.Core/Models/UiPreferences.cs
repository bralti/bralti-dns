using System;
using System.Runtime.Serialization;

namespace BraltiDNS.Core.Models
{
    [DataContract]
    public sealed class UiPreferences
    {
        public const int CurrentSchemaVersion = 1;
        public const string LanguageEnglish = "en";
        public const string LanguageArabic = "ar";

        public UiPreferences()
        {
            SchemaVersion = CurrentSchemaVersion;
            Language = LanguageEnglish;
            AdvancedExpanded = false;
            HasShownTrayNotice = false;
        }

        [DataMember(Name = "schemaVersion", Order = 1)]
        public int SchemaVersion { get; set; }

        [DataMember(Name = "language", Order = 2)]
        public string Language { get; set; }

        [DataMember(Name = "advancedExpanded", Order = 3)]
        public bool AdvancedExpanded { get; set; }

        [DataMember(Name = "hasShownTrayNotice", Order = 4)]
        public bool HasShownTrayNotice { get; set; }

        public static string NormalizeLanguage(string languageCode)
        {
            if (!string.IsNullOrEmpty(languageCode) &&
                string.Equals(languageCode.Trim(), LanguageArabic, StringComparison.OrdinalIgnoreCase))
            {
                return LanguageArabic;
            }

            return LanguageEnglish;
        }

        public static string ResolveDefaultLanguage(string osTwoLetterIsoLanguageName)
        {
            if (!string.IsNullOrEmpty(osTwoLetterIsoLanguageName) &&
                string.Equals(osTwoLetterIsoLanguageName.Trim(), LanguageArabic, StringComparison.OrdinalIgnoreCase))
            {
                return LanguageArabic;
            }

            return LanguageEnglish;
        }

        public static UiPreferences CreateDefault(string osTwoLetterIsoLanguageName)
        {
            UiPreferences prefs = new UiPreferences();
            prefs.SchemaVersion = CurrentSchemaVersion;
            prefs.Language = ResolveDefaultLanguage(osTwoLetterIsoLanguageName);
            prefs.AdvancedExpanded = false;
            prefs.HasShownTrayNotice = false;
            return prefs;
        }

        public UiPreferences Clone()
        {
            UiPreferences copy = new UiPreferences();
            copy.SchemaVersion = SchemaVersion;
            copy.Language = NormalizeLanguage(Language);
            copy.AdvancedExpanded = AdvancedExpanded;
            copy.HasShownTrayNotice = HasShownTrayNotice;
            return copy;
        }
    }
}
