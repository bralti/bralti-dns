using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace BraltiDNS.UI.Localization
{
    public static class StringsAr
    {
        private static readonly ReadOnlyDictionary<string, string> Entries =
            new ReadOnlyDictionary<string, string>(Build());

        public static IDictionary<string, string> All
        {
            get { return Entries; }
        }

        private static Dictionary<string, string> Build()
        {
            Dictionary<string, string> map = new Dictionary<string, string>();

            // App & Navigation
            map["App.BrandName"] = "BraltiDNS";
            map["App.WindowTitle"] = "BraltiDNS";
            map["Nav.Settings"] = "الإعدادات";
            map["Nav.BackTooltip"] = "العودة إلى الرئيسية";
            map["Nav.SettingsTooltip"] = "فتح الإعدادات";

            // Status Pills
            map["Status.Pill.Disconnected"] = "غير متصل";
            map["Status.Pill.Connecting"] = "جاري الاتصال…";
            map["Status.Pill.Disconnecting"] = "جاري قطع الاتصال…";
            map["Status.Pill.Protected"] = "محمي";
            map["Status.Pill.Reconnecting"] = "جاري إعادة الاتصال…";
            map["Status.Pill.Error"] = "يتطلب انتباهاً";

            // Home View
            map["Home.Headline.Disconnected"] = "الحماية متوقفة";
            map["Home.Headline.Connecting"] = "جاري الاتصال…";
            map["Home.Headline.Disconnecting"] = "جاري قطع الاتصال…";
            map["Home.Headline.Protected"] = "اتصالك محمي";
            map["Home.Headline.Reconnecting"] = "جاري إعادة الاتصال…";
            map["Home.Headline.ErrorStart"] = "تعذّر تشغيل الحماية";
            map["Home.Headline.ErrorStopped"] = "توقفت الحماية";

            map["Home.Subtitle.Disconnected"] = "فعّل المفتاح لتجاوز حجب مزوّد الإنترنت بدون زيادة في زمن الاستجابة.";
            map["Home.Subtitle.DisconnectedServicePaused"] = "الخدمة الدائمة متوقفة مؤقتاً. فعّل المفتاح لاستئناف الحماية.";
            map["Home.Subtitle.Connecting"] = "جاري تشغيل فلتر الشبكة والـ DNS المحلي…";
            map["Home.Subtitle.Disconnecting"] = "جاري إغلاق فلتر الشبكة بأمان…";
            map["Home.Subtitle.Protected"] = "تجاوز الحجب والـ DNS المحلي يعمل الآن بدون زيادة في زمن الاستجابة.";
            map["Home.Subtitle.Reconnecting"] = "انقطع الاتصال. جاري إعادة المحاولة تلقائياً ({0} من {1})…";
            map["Home.Subtitle.Error"] = "الحماية متوقفة. راجع التنبيه أدناه لحل المشكلة.";

            map["Home.Action.StopRetrying"] = "إيقاف المحاولة";
            map["Home.Badge.ServiceActive"] = "الخدمة الدائمة نشطة";
            map["Home.Badge.ServicePaused"] = "الخدمة الدائمة مثبّتة (متوقفة مؤقتاً)";
            map["Home.A11y.ToggleSwitch"] = "مفتاح تشغيل وإيقاف الحماية";
            map["Home.A11y.ToggleHelpOn"] = "اضغط لإيقاف الحماية";
            map["Home.A11y.ToggleHelpOff"] = "اضغط لتفعيل الحماية";

            // Settings General
            map["Settings.Section.General"] = "عام";
            map["Settings.Language.Title"] = "اللغة";
            map["Settings.Language.English"] = "English";
            map["Settings.Language.Arabic"] = "العربية";
            map["Settings.Startup.Title"] = "التشغيل مع ويندوز";
            map["Settings.Startup.Subtitle"] = "تشغيل التطبيق بهدوء في شريط المهام عند تسجيل الدخول.";
            map["Settings.Service.Title"] = "الخدمة الدائمة في الخلفية";
            map["Settings.Service.SubtitleOff"] = "تبدأ قبل تسجيل الدخول وتستمر بعد إغلاق التطبيق. عند إيقافها، يؤدي الخروج من شريط المهام إلى إيقاف الحماية بالكامل.";
            map["Settings.Service.SubtitleOn"] = "تعمل تلقائياً عند إقلاع ويندوز. إغلاق أيقونة شريط المهام يُبقي الحماية نشطة في الخلفية.";

            // Settings Advanced & Presets
            map["Settings.Advanced.Title"] = "إعدادات متقدمة";
            map["Settings.Advanced.Subtitle"] = "ملف المزوّد، الـ DNS والتشخيص";
            map["Settings.Preset.Title"] = "ملف مزوّد الإنترنت";
            map["Settings.Preset.0.Name"] = "تركيا القياسي (موصى به)";
            map["Settings.Preset.0.Desc"] = "أفضل توازن بين الثبات والسرعة لمزوّدي Türk Telekom وVodafone وTürksat.";
            map["Settings.Preset.1.Name"] = "سوبر أونلاين — بديل 1";
            map["Settings.Preset.1.Desc"] = "مضبوط بعدد قفزات أقل (TTL 3) لاتصالات ألياف Turkcell Superonline.";
            map["Settings.Preset.2.Name"] = "سوبر أونلاين — بديل 2";
            map["Settings.Preset.2.Desc"] = "وضع TTL التلقائي لخطوط Superonline أو أجهزة التوجيه التي ترفض TTL الثابت.";
            map["Settings.Preset.3.Name"] = "تركيا المتقدّم (تجاوز قوي)";
            map["Settings.Preset.3.Desc"] = "أقصى وضع للتجاوز مع حظر QUIC/HTTP3 لإجبار المتصفح على التجزئة.";
            map["Settings.Preset.4.Name"] = "وضع التوافق القياسي";
            map["Settings.Preset.4.Desc"] = "تجاوز محافظ وهادئ للشبكات ذات الفلترة الأخف.";
            map["Settings.Preset.5.Name"] = "وسائط تشغيل مخصّصة";
            map["Settings.Preset.5.Desc"] = "تحديد معاملات محرك GoodbyeDPI يدوياً.";

            // DNS Resolver
            map["Settings.Dns.Title"] = "خادم الـ DNS";
            map["Settings.Dns.Yandex"] = "Yandex (افتراضي)";
            map["Settings.Dns.Quad9"] = "Quad9 (سريع)";
            map["Settings.Dns.Hint"] = "يعيد توجيه المنفذ 53 محلياً (Yandex :1253 أو Quad9 :9953) دون تعديل إعدادات شبكة ويندوز.";

            // Custom Arguments
            map["Settings.CustomArgs.Label"] = "وسائط المحرك المخصّصة";
            map["Settings.CustomArgs.Placeholder"] = "-5 --set-ttl 5 --dns-addr 77.88.8.8 --dns-port 1253";
            map["Settings.CustomArgs.Save"] = "حفظ";
            map["Settings.CustomArgs.SaveAndApply"] = "حفظ وتطبيق";
            map["Settings.CustomArgs.Reset"] = "استعادة الافتراضي";
            map["Settings.CustomArgs.Saved"] = "تم حفظ الوسائط المخصّصة.";
            map["Settings.CustomArgs.ValEmpty"] = "أدخل وسيط تشغيل واحداً على الأقل قبل الحفظ.";
            map["Settings.CustomArgs.ValQuotes"] = "يوجد علامات اقتباس غير متوازنة. أغلق جميع علامات الاقتباس وحاول مجدداً.";
            map["Settings.CustomArgs.ValUnsafeChars"] = "رموز أوامر النظام (&، |، ;، >، <، `، $) غير مسموح بها.";
            map["Settings.CustomArgs.ValRestrictedFlag"] = "خيارات قراءة الملفات مثل --blacklist معطّلة لأسباب أمنية.";
            map["Settings.CustomArgs.ValInvalidArgs"] = "يحتوي على خيار غير معروف أو قيمة غير صالحة أو تركيبة غير متوافقة.";

            // Diagnostics & Footer
            map["Settings.Diag.Title"] = "التشخيص والسجلات";
            map["Settings.Diag.LineCount"] = "{0} / 1,000 سطر";
            map["Settings.Diag.Copy"] = "نسخ السجلات";
            map["Settings.Diag.Copied"] = "تم النسخ";
            map["Settings.Diag.Clear"] = "مسح";
            map["Settings.Diag.Empty"] = "لا توجد أحداث تشخيص مسجّلة بعد.";
            map["Settings.Footer.Version"] = "BraltiDNS v{0}";
            map["Settings.Footer.Website"] = "bralti.com";
            map["Settings.Footer.License"] = "مفتوح المصدر • Apache 2.0";

            // Tray Tooltips & Menu (all <= 63 chars for Win32 NotifyIcon.Text)
            map["Tray.Tooltip.Disconnected"] = "BraltiDNS — غير متصل";
            map["Tray.Tooltip.Connecting"] = "BraltiDNS — جاري الاتصال…";
            map["Tray.Tooltip.Disconnecting"] = "BraltiDNS — جاري قطع الاتصال…";
            map["Tray.Tooltip.Protected"] = "BraltiDNS — محمي";
            map["Tray.Tooltip.ProtectedService"] = "BraltiDNS — محمي (خدمة دائمة)";
            map["Tray.Tooltip.Reconnecting"] = "BraltiDNS — جاري إعادة الاتصال…";
            map["Tray.Tooltip.Error"] = "BraltiDNS — يتطلب انتباهاً";

            map["Tray.Menu.Open"] = "فتح BraltiDNS";
            map["Tray.Menu.Connect"] = "اتصال";
            map["Tray.Menu.Disconnect"] = "قطع الاتصال";
            map["Tray.Menu.Connecting"] = "جاري الاتصال…";
            map["Tray.Menu.Disconnecting"] = "جاري قطع الاتصال…";
            map["Tray.Menu.ServiceActive"] = "الخدمة الدائمة: نشطة";
            map["Tray.Menu.ServicePaused"] = "الخدمة الدائمة: متوقفة مؤقتاً";
            map["Tray.Menu.ServiceOff"] = "الخدمة الدائمة: متوقفة";
            map["Tray.Menu.Settings"] = "الإعدادات";
            map["Tray.Menu.ExitStop"] = "إنهاء BraltiDNS";
            map["Tray.Menu.ExitKeepService"] = "إغلاق الأيقونة (إبقاء الخدمة نشطة)";
            map["Tray.Notice.MinimizedTitle"] = "يعمل BraltiDNS في الخلفية";
            map["Tray.Notice.MinimizedBody"] = "انقر على أيقونة الدرع في شريط المهام في أي وقت لإعادة الفتح.";

            // Error Actions & Codes
            map["Error.Action.TryAgain"] = "إعادة المحاولة";
            map["Error.Action.OpenSettings"] = "فتح الإعدادات";
            map["Error.Action.ViewDiagnostics"] = "عرض التشخيص";
            map["Error.Action.Dismiss"] = "إغلاق";
            map["Error.Code.Numeric"] = "الرمز {0}";

            map["Error.BinaryMissing.Tag"] = "المحرك مفقود";
            map["Error.BinaryMissing.Title"] = "ملف محرك الحماية غير موجود";
            map["Error.BinaryMissing.Body"] = "الملفات الأساسية مفقودة أو أزالها برنامج الحماية. أعد تثبيت BraltiDNS لاستعادتها.";

            map["Error.DriverMissing.Title"] = "ملف تعريف الشبكة مفقود";
            map["Error.DriverMissing.Body"] = "تعذّر العثور على ملف WinDivert64.sys. راجع الحجر الصحي في برنامج الحماية أو أعد تثبيت BraltiDNS.";

            map["Error.DriverSignature.Title"] = "تم حظر توقيع التعريف";
            map["Error.DriverSignature.Body"] = "رفض ويندوز توقيع تعريف WinDivert (غالباً بسبب سياسات Secure Boot أو تكامل الذاكرة).";

            map["Error.DriverIncompatible.Title"] = "تعارض مع تعريف شبكة آخر";
            map["Error.DriverIncompatible.Body"] = "هناك تطبيق آخر يستخدم إصداراً غير متوافق من WinDivert. أغلق أدوات تجاوز الحجب أو VPN الأخرى أو أعد تشغيل الجهاز.";

            map["Error.ServiceDeletePending.Title"] = "خدمة ويندوز لا تزال قيد الإغلاق";
            map["Error.ServiceDeletePending.Body"] = "يقوم ويندوز بإنهاء إزالة خدمة سابقة. أغلق نافذة الخدمات (services.msc) أو أعد تشغيل الجهاز ثم حاول مجدداً.";

            map["Error.DriverBlockedAv.Title"] = "تم حظر التعريف من قِبل أمان ويندوز";
            map["Error.DriverBlockedAv.Body"] = "قام برنامج الحماية أو «تكامل الذاكرة» بحظر WinDivert. اسمح لـ BraltiDNS في إعدادات الأمان وحاول مجدداً.";

            map["Error.BfeDisabled.Title"] = "محرك جدار حماية ويندوز متوقف";
            map["Error.BfeDisabled.Body"] = "خدمة التصفية الأساسية (BFE) غير قيد التشغيل. فعّل جدار حماية ويندوز أو خدمة BFE ثم حاول مجدداً.";

            map["Error.InvalidArgs.Tag"] = "إعدادات غير صالحة";
            map["Error.InvalidArgs.Title"] = "وسائط تشغيل مخصّصة غير صالحة";
            map["Error.InvalidArgs.Body"] = "أحد الخيارات المخصّصة غير مدعوم أو غير آمن. افتح الإعدادات ← إعدادات متقدمة لتعديله أو استعادة الافتراضي.";

            map["Error.ServiceUnreachable.Tag"] = "الخدمة متوقفة";
            map["Error.ServiceUnreachable.Title"] = "تعذّر الوصول إلى الخدمة الخلفية";
            map["Error.ServiceUnreachable.Body"] = "لم نتمكن من الاتصال بخدمة BraltiDNS. حاول مجدداً أو أصلح التثبيت عبر مثبّت BraltiDNS.";

            map["Error.UacDenied.Tag"] = "مطلوب صلاحية";
            map["Error.UacDenied.Title"] = "مطلوب موافقة المسؤول";
            map["Error.UacDenied.Body"] = "تم إلغاء طلب الصلاحيات، لذلك تم الإبقاء على إعداداتك السابقة دون تغيير.";

            map["Error.StartupTimeout.Tag"] = "انتهاء المهلة";
            map["Error.StartupTimeout.Title"] = "استغرق تشغيل الحماية وقتاً طويلاً";
            map["Error.StartupTimeout.Body"] = "لم يؤكد الفلتر المحلي التفعيل في الوقت المحدد. حاول مجدداً أو جرّب ملف مزوّد آخر من الإعدادات ← إعدادات متقدمة.";

            map["Error.StopTimeout.Tag"] = "مهلة الإيقاف";
            map["Error.StopTimeout.Title"] = "لم تتوقف الحماية بشكل طبيعي";
            map["Error.StopTimeout.Body"] = "استغرق إغلاق المحرك الخلفي وقتاً أطول من المعتاد. حاول قطع الاتصال مجدداً أو راجع التشخيص.";

            map["Error.RecoveryExhausted.Title"] = "توقفت الحماية بشكل غير متوقع";
            map["Error.RecoveryExhausted.Body"] = "فشلت إعادة الاتصال التلقائية بعد 3 محاولات. تحقّق من اتصال الشبكة أو جرّب ملف مزوّد آخر.";

            map["Error.ConfigRecovered.Tag"] = "استعادة الإعدادات";
            map["Error.ConfigRecovered.Title"] = "تمت استعادة الإعدادات الافتراضية";
            map["Error.ConfigRecovered.Body"] = "تعذّرت قراءة ملف الإعدادات السابق، لذا تم استرجاع الإعدادات الافتراضية الآمنة تلقائياً.";

            map["Error.Unknown.Title"] = "حدث خطأ غير متوقع";
            map["Error.Unknown.Body"] = "تعذّر تحديث حالة الحماية (رمز الخطأ {0}). حاول مجدداً أو انسخ سجلات التشخيص للمراجعة.";

            return map;
        }
    }
}
