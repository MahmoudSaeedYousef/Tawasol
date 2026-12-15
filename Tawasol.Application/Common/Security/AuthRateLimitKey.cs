using System.Security.Cryptography;
using System.Text;

namespace Tawasol.Application.Common.Security;

// مفاتيح تقسيم حد المحاولات لمسارات الدخول (login/register/refresh).
// الحد مش رقم واحد للكل: كل عميل ليه عدّاده لوحده، فمستخدمين كتير ورا نفس
// عنوان الشبكة (NAT قرية أو شركة اتصالات) ما يزحموش بعض، وفي نفس الوقت
// المحاولات على نفس الرقم من نفس العنوان بتتعدّ وتتوقف عند الحد.
// رقم الهاتف ورمز التجديد ما بيتحطوش في المفتاح زي ما هما: بيتحط هاشهم بس،
// فالمفتاح ما بيكشفش بيانات شخصية ولا سر، وبيفضل ثابت لنفس القيمة.
public static class AuthRateLimitKey
{
    // توحيد صيغة الرقم قبل الهاش: 0100... و+20100... و0020100... لازم يطلعوا
    // نفس المفتاح، وإلا تغيير الصيغة يبقى طريقة لتجاوز الحد.
    public static string? NormalizePhone(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber)) return null;

        var digits = new string(phoneNumber.Where(char.IsDigit).ToArray());
        if (digits.Length == 0) return null;

        // 0020... صيغة دولية بمقدمة 00
        if (digits.StartsWith("0020", StringComparison.Ordinal))
            digits = digits[2..];

        // 20... من غير صفر البداية: 2010xxxxxxxx (12 رقم) تبقى 010xxxxxxxx
        if (digits.Length == 12 && digits.StartsWith("20", StringComparison.Ordinal))
            digits = "0" + digits[2..];

        return digits;
    }

    // هاش ثابت لقيمة حساسة (رقم هاتف بعد التوحيد، أو رمز تجديد) عشان
    // تتستخدم في مفتاح التقسيم من غير ما القيمة نفسها تتخزن أو تظهر.
    public static string Hash(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim()));
        return Convert.ToHexString(hash)[..32];
    }

    // مفتاح الدخول/التسجيل: العنوان + هاش الرقم. لو الرقم مش متاح
    // (جسم طلب ناقص أو مش JSON) بنرجع للعنوان لوحده.
    public static string ForPhone(string? ipAddress, string? phoneNumber)
    {
        var ip = Ip(ipAddress);
        var normalized = NormalizePhone(phoneNumber);
        return normalized is null ? ip : $"{ip}|phone:{Hash(normalized)}";
    }

    // نفس مفتاح الرقم بس الهاش محسوب قبل كده (الوسيط بيقرأ الجسم ويحسبه،
    // فالرقم نفسه ما بيعديش على مفتاح التقسيم).
    public static string ForPhoneHash(string? ipAddress, string? phoneHash) =>
        string.IsNullOrWhiteSpace(phoneHash) ? Ip(ipAddress) : $"{Ip(ipAddress)}|phone:{phoneHash}";

    // مفتاح التجديد: العنوان + هاش رمز التجديد، فكل جلسة ليها عدّادها
    // وتخمين رمز من عنوان واحد بيتوقف عند الحد.
    public static string ForRefreshTokenHash(string? ipAddress, string? refreshTokenHash) =>
        string.IsNullOrWhiteSpace(refreshTokenHash)
            ? Ip(ipAddress)
            : $"{Ip(ipAddress)}|refresh:{refreshTokenHash}";

    // مفتاح المستخدم المسجل: العنوان + معرّف المستخدم (لما التوكن موجود
    // ومفيش معرّف تاني في جسم الطلب).
    public static string ForUser(string? ipAddress, string? userId) =>
        string.IsNullOrWhiteSpace(userId) ? Ip(ipAddress) : $"{Ip(ipAddress)}|user:{userId.Trim()}";

    public static string ForIp(string? ipAddress) => Ip(ipAddress);

    private static string Ip(string? ipAddress) =>
        $"ip:{(string.IsNullOrWhiteSpace(ipAddress) ? "unknown" : ipAddress.Trim())}";
}
