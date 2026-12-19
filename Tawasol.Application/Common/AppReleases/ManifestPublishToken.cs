using System.Security.Cryptography;
using System.Text;

namespace Tawasol.Application.Common.AppReleases;

// اعتماد خدمة مقيّد لنشر بيان الإصدار من CI بس: workflow النشر
// بيحفظ البيان الموقّع أخيرًا بعد رفع الـAPK والتحقق منه، وممنوع
// يستخدم توكن دخول الحكيم الشخصي. الاعتماد ده صلاحيته حفظ/تفعيل
// بيان موقّع فقط — لا إدارة ولا إيقاف ولا تدرج ولا قراءة إدارية.
//
// على السيرفر بيتحفظ هاش SHA-256 للتوكن بس في الإعداد
// AppReleases:ManifestPublishTokenSha256 (بيئة الخادم)، والقيمة
// الخام عند محمود في سر GitHub WASEL_MANIFEST_PUBLISH_TOKEN.
// تسريب إعداد السيرفر لوحده ما يديش توكن صالح، والمقارنة ثابتة
// الزمن عشان التخمين بالتوقيت ما ينفعش.
public static class ManifestPublishToken
{
    public const string ConfigKey = "AppReleases:ManifestPublishTokenSha256";

    // فاعل التدقيق المعروف لحفظ البيان من CI، عشان سجل التغييرات
    // يفرّق بين حفظ الحكيم بنفسه وحفظ أكشن النشر.
    public static readonly Guid CiActorId =
        Guid.Parse("c1a0b000-0000-4000-8000-000000000001");

    public const string CiActorSource = "ci-publish";

    // الاعتماد مهيأ على السيرفر؟ هاش SHA-256 كامل بصيغة hex.
    public static bool IsConfigured(string? configuredSha256Hex) =>
        TryParseHash(configuredSha256Hex, out _);

    // التوكن المقدَّم في هيدر Authorization: Bearer مطابق للهاش
    // المهيأ؟ أي نقص أو شكل غلط = رفض، من غير ما نقول السبب بالضبط.
    public static bool IsValid(string? presentedToken, string? configuredSha256Hex)
    {
        if (string.IsNullOrWhiteSpace(presentedToken)
            || !TryParseHash(configuredSha256Hex, out var expectedHash))
            return false;

        var presentedHash = SHA256.HashData(
            Encoding.UTF8.GetBytes(presentedToken.Trim()));
        return CryptographicOperations.FixedTimeEquals(presentedHash, expectedHash);
    }

    private static bool TryParseHash(string? hex, out byte[] hash)
    {
        hash = [];
        var value = hex?.Trim();
        if (value is null || value.Length != 64)
            return false;
        try
        {
            hash = Convert.FromHexString(value);
            return hash.Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
