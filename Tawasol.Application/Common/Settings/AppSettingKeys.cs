namespace Tawasol.Application.Common.Settings;

public static class AppSettingKeys
{
    // التواصل: رقم واتساب الدعم زي ما بيتخزن (بصيغة دولية من غير +)، والصيغة
    // اللي بتتعرض للمستخدم في الواجهة.
    public const string SupportWhatsAppNumber = "support.whatsappNumber";
    public const string SupportWhatsAppDisplay = "support.whatsappDisplay";

    // الأسماء: القرية واللجنة. النصوص اللي بتتكرر في التطبيق بتتبني من الاتنين دول.
    public const string VillageName = "village.name";
    public const string CommitteeName = "committee.name";

    // مفتاح الحكيم لاستقبال «شكوى أو اقتراح»: true (الافتراضي) =
    // الاستقبال مفتوح، وfalse = مقفول والعملاء بيخفوا المدخل.
    // بيظهر في الإعدادات العامة باسم feedbackEnabled.
    public const string FeedbackEnabled = "feedback.enabled";

    public const string FeedbackEnabledDescription =
        "استقبال رسائل الشكاوى والاقتراحات: تشغيله بيفتح الإرسال للزائر والمستخدم، وإيقافه بيقفل الاستقبال وبيخفي المدخل.";

    // المفاتيح اللي الإعدادات العامة بتقراها ولوحة الحكيم بتعرضها
    public static string[] PublicSettingsKeys() =>
        [SupportWhatsAppNumber, SupportWhatsAppDisplay, VillageName, CommitteeName, FeedbackEnabled];

    // قفل/فتح فحص موقع التسليم من صفحة إعدادات المدير
    public const string DeliveryLocationVerificationEnabled = "Delivery:LocationVerification:Enabled";

    // مفتاح مؤقت عند الحكيم لقواعد حد المحاولات كلها (حدود المعدل
    // وسقف تبرع الضيف اليومي): true (الافتراضي) = شغالة، وfalse =
    // موقوفة مؤقتاً للكل وقت التجربة لحد ما الحكيم يرجّعها.
    // استثناءات أجهزة/حسابات التجربة بتفضل شغالة في الحالتين.
    public const string RateLimitingEnabled = "rateLimiting.enabled";

    // الوصف اللي بيظهر جنب المفتاح المؤقت، وبيتخزن مع الصف أول مرة
    public const string RateLimitingEnabledDescription =
        "مؤقت: تشغيل/إيقاف قواعد حد المحاولات كلها وقت التجربة. الإيقاف مؤقت ولازم يرجع للتشغيل بعد التجربة.";

    // مفتاح استقبال بلاغات «بلّغ عن حالة» عند الحكيم: true
    // (الافتراضي) = الاستقبال شغال ومدخل البلاغ ظاهر، وfalse =
    // مقفول مؤقتاً (POST بيرجع 403 والمدخل بيختفي من الإعدادات
    // العامة). البلاغات اللي وصلت قبل القفل بتفضل عند الحكيم.
    public const string CaseReportsEnabled = "caseReports.enabled";

    // الوصف اللي بيظهر جنب المفتاح، وبيتخزن مع الصف أول مرة
    public const string CaseReportsEnabledDescription =
        "استقبال بلاغات «بلّغ عن حالة» عن أسر محتاجة. الإيقاف مؤقت: المدخل بيختفي والبلاغات الجديدة بتترفض لحد ما يرجع للتشغيل.";
}
