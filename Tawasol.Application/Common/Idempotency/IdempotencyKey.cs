using Microsoft.EntityFrameworkCore;

namespace Tawasol.Application.Common.Idempotency;

// مفتاح منع تكرار الإنشاء: العميل بيولّده مرة لكل محاولة إرسال ويثبّته عند
// إعادة المحاولة بعد فشل شبكي. بنخزّنه مسبوقاً بنطاق صاحب الطلب عشان نفس
// المفتاح من مستخدم تاني ما يرجّعش سجل مش بتاعه. من غير مفتاح = السلوك القديم.
public static class IdempotencyKey
{
    public const int MaxLength = 128;

    public static string? Scope(string scope, string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        key = key.Trim();
        if (key.Length > MaxLength || key.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')))
            throw new ArgumentException("Idempotency-Key غير صالح.");
        return $"{scope}:{key}";
    }

    // سباق طلبين بنفس المفتاح: الفهرس الفريد بيوقع التاني، وساعتها بنقرأ
    // السجل اللي كسب ونرجّعه بدل ما نرد بخطأ.
    public static bool IsUniqueViolation(Exception ex) =>
        ex is DbUpdateException
        && (ex.InnerException?.Message.Contains("IdempotencyKey") == true
            || ex.Message.Contains("IdempotencyKey"));
}
