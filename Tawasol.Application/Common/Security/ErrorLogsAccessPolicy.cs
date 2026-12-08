using Microsoft.Extensions.Configuration;

namespace Tawasol.Application.Common.Security;

/// <summary>
/// مين مسموح له يشوف سجل أخطاء السيرفر.
///
/// الافتراضي دلوقتي: كل حساب دوره Hakim مسموح. لو حبيت تقصرها على أرقام
/// معينة، فعّل Admin:ErrorLogsRestrictToPhones = true وحط الأرقام في
/// Admin:ErrorLogsPhones، وساعتها أي رقم مش في القايمة بيترفض.
///
/// السجل ده فيه مسارات ورسائل أخطاء داخلية، عشان كده لو التقييد شغال
/// والقايمة فاضية، بنقفل على الكل ما بنفتحش.
/// </summary>
public static class ErrorLogsAccessPolicy
{
    public const string PhonesKey = "Admin:ErrorLogsPhones";
    public const string RestrictKey = "Admin:ErrorLogsRestrictToPhones";

    public static bool IsAllowed(string? phoneNumber, bool isHakim, IConfiguration configuration)
    {
        if (!isHakim) return false;

        // التقييد مقفول (الافتراضي): كل الحكماء مسموح لهم
        if (!IsRestricted(configuration)) return true;

        if (string.IsNullOrWhiteSpace(phoneNumber)) return false;

        var normalized = Normalize(phoneNumber);
        if (normalized.Length == 0) return false;

        foreach (var candidate in configuration.GetSection(PhonesKey).GetChildren())
        {
            var value = candidate.Value;
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (Normalize(value) == normalized) return true;
        }

        return false;
    }

    private static bool IsRestricted(IConfiguration configuration)
    {
        var raw = configuration[RestrictKey];
        return bool.TryParse(raw, out var restricted) && restricted;
    }

    /// أرقام الموبايل المصرية بتتكتب 01xxxxxxxxx أو +201xxxxxxxxx، فبنوحّد
    /// الشكلين لنفس القيمة قبل المقارنة.
    private static string Normalize(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length == 0) return string.Empty;

        if (digits.StartsWith("20", StringComparison.Ordinal) && digits.Length == 12)
            digits = "0" + digits[2..];

        return digits;
    }
}
