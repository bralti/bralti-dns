using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using BraltiDNS.Core.Models;

namespace BraltiDNS.UI.Localization
{
    public sealed class LocalizationService
    {
        public const string LanguageEnglish = UiPreferences.LanguageEnglish;
        public const string LanguageArabic = UiPreferences.LanguageArabic;

        private string _currentLanguage;
        private IDictionary<string, string> _activeMap;

        public LocalizationService()
            : this(ResolveDefaultLanguage(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName))
        {
        }

        public LocalizationService(string initialLanguage)
        {
            _currentLanguage = UiPreferences.NormalizeLanguage(initialLanguage);
            _activeMap = _currentLanguage == LanguageArabic ? StringsAr.All : StringsEn.All;
        }

        public event EventHandler LanguageChanged;

        public string CurrentLanguage
        {
            get { return _currentLanguage; }
        }

        public bool IsRtl
        {
            get { return string.Equals(_currentLanguage, LanguageArabic, StringComparison.Ordinal); }
        }

        public FlowDirection FlowDirection
        {
            get { return IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; }
        }

        public void SetLanguage(string languageCode)
        {
            string normalized = UiPreferences.NormalizeLanguage(languageCode);
            if (string.Equals(_currentLanguage, normalized, StringComparison.Ordinal))
            {
                return;
            }

            _currentLanguage = normalized;
            _activeMap = normalized == LanguageArabic ? StringsAr.All : StringsEn.All;

            EventHandler handler = LanguageChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            string value;
            if (_activeMap.TryGetValue(key, out value))
            {
                return value;
            }

            if (StringsEn.All.TryGetValue(key, out value))
            {
                return value;
            }

            return key;
        }

        public string Format(string key, params object[] args)
        {
            string template = Get(key);
            if (args == null || args.Length == 0)
            {
                return template;
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        public static string ResolveDefaultLanguage(string osTwoLetterIsoLanguageName)
        {
            return UiPreferences.ResolveDefaultLanguage(osTwoLetterIsoLanguageName);
        }

        public static string IsolateLtr(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return string.Empty;
            }

            return "\u2066" + token + "\u2069";
        }
    }
}
