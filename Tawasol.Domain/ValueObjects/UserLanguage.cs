namespace Tawasol.Domain.ValueObjects;

/// <summary>
/// لغة واجهة المستخدم المحفوظة على الحساب: عربي مصري (الافتراضي)
/// أو إنجليزي. هي اللي بتحدد لغة نصوص الإشعارات المحفوظة وصياغة
/// الـpush على شاشة القفل، فالموبايل بيزامنها مع اختياره في
/// الإعدادات، وأي قيمة مش معروفة بترجع للعربي بدل ما تكسر إشعار.
/// </summary>
public static class UserLanguage
{
    public const string Arabic = "ar";
    public const string English = "en";
    public const int MaxLength = 5;

    /// <summary>بيقبل ar وar-EG وen وen-US بأي حالة حروف، وغير كده عربي.</summary>
    public static string Normalize(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return Arabic;
        var code = language.Trim().ToLowerInvariant();
        if (code == English || code.StartsWith("en-", StringComparison.Ordinal))
            return English;
        return Arabic;
    }

    public static bool IsEnglish(string? language) =>
        Normalize(language) == English;
}
