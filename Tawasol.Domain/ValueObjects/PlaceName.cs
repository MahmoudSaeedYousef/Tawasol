using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.ValueObjects;

// تنضيف اسم المكان (محافظة أو قرية/مركز): المسافات اللي على الأطراف بتتشال،
// والنص الفاضي أو المسافات لوحدها بيبقى null (مفيش مكان)، وأي قيمة أطول من
// حد العمود بتترفض برسالة واضحة بدل ما تتقطع أو تفشل على الداتابيز.
public static class PlaceName
{
    // نفس طول العمود في الداتابيز (Governorate / Village)
    public const int MaxLength = 100;

    public static string? Normalize(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();

        if (trimmed.Length > MaxLength)
            throw new DomainException($"{fieldName} أطول من {MaxLength} حرف.");

        return trimmed;
    }
}
