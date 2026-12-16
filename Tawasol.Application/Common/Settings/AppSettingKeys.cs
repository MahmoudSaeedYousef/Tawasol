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

    public static string[] PublicContactAndIdentityKeys() =>
        [SupportWhatsAppNumber, SupportWhatsAppDisplay, VillageName, CommitteeName];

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
}
