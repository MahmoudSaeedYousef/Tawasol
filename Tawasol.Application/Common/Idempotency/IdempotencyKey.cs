using Microsoft.EntityFrameworkCore;

namespace Tawasol.Application.Common.Idempotency;

// مفتاح منع تكرار الإنشاء: العميل بيولّده مرة لكل محاولة إرسال ويثبّته عند
// إعادة المحاولة بعد فشل شبكي. بنخزّنه مسبوقاً بنطاق صاحب الطلب عشان نفس
// المفتاح من مستخدم تاني ما يرجّعش سجل مش بتاعه. من غير مفتاح = السلوك القديم.
public static class IdempotencyKey
{
    public const int MaxLength = 128;

    // مفتاح صالح الشكل؟ الفاضي صالح (يعني من غير منع تكرار). بيتنادى
    // من الـvalidators عشان المفتاح الغلط يطلع 400 برسالة عربية من
    // التحقق، مش استثناء يوصل 500.
    public static bool IsValid(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return true;
        key = key.Trim();
        return key.Length <= MaxLength
            && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
    }

    public static string? Scope(string scope, string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (!IsValid(key))
            throw new ArgumentException("مفتاح منع التكرار (Idempotency-Key) غير صالح.");
        return $"{scope}:{key.Trim()}";
    }

    // سباق طلبين بنفس المفتاح: الفهرس الفريد بيوقع التاني، وساعتها بنقرأ
    // السجل اللي كسب ونرجّعه بدل ما نرد بخطأ.
    public static bool IsUniqueViolation(Exception ex) =>
        ex is DbUpdateException
        && (ex.InnerException?.Message.Contains("IdempotencyKey") == true
            || ex.Message.Contains("IdempotencyKey"));
}
