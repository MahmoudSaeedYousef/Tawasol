namespace Tawasol.Domain.ValueObjects;

// صيغة واحدة لرقم الموبايل المصري في كل النظام (قرار محمود
// 2026-12-19): 01xxxxxxxxx (11 رقم). 010… و+2010… و002010… و2010…
// كلهم نفس الرقم وبيتخزنوا وبيتدور عليهم بالصيغة دي بس، فمفيش حسابين
// لنفس الرقم بصيغتين والدخول ما يفشلش عشان الصيغة اختلفت.
// الأرقام العربية المشرقية (٠١٠…) بتتحول لأرقام لاتينية الأول.
// أي رقم مش موبايل مصري معروف بيعدي بأرقامه بس زي ما هو (توافق مع
// حسابات قديمة/تجريبية)، من غير رفض جديد ما كانش موجود.
public static class PhoneNumber
{
    public static string Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return string.Empty;

        var digits = new string(phone
            .Select(ToLatinDigit)
            .Where(char.IsDigit)
            .ToArray());

        // +20 / 0020 / 20 قبل الرقم المحلي: نشيل كود الدولة ونرجع الصفر
        if (digits.StartsWith("0020", StringComparison.Ordinal) && digits.Length == 14)
            digits = "0" + digits[4..];
        else if (digits.StartsWith("20", StringComparison.Ordinal) && digits.Length == 12)
            digits = "0" + digits[2..];

        return digits;
    }

    // موبايل مصري بصيغته الموحدة: 010/011/012/015 + 8 أرقام
    public static bool IsEgyptianMobile(string? normalized) =>
        normalized is { Length: 11 }
        && normalized[0] == '0'
        && normalized[1] == '1'
        && normalized[2] is '0' or '1' or '2' or '5'
        && normalized.All(char.IsDigit);

    // كل الصيغ اللي ممكن يكون الرقم متخزن بيها في صفوف قديمة، عشان
    // البحث والتحقق من التكرار يلاقوه قبل ما الـmigration توحّده،
    // وعشان صف متعارض (حسابين بصيغتين) ما يندمجش بصمت: التسجيل
    // الجديد بيترفض والحكيم يحسم التعارض بنفسه.
    public static IReadOnlyList<string> Variants(string? phone)
    {
        var normalized = Normalize(phone);
        if (normalized.Length == 0)
            return Array.Empty<string>();

        var variants = new List<string> { normalized };
        if (IsEgyptianMobile(normalized))
        {
            var withoutZero = normalized[1..];
            variants.Add("+20" + withoutZero);
            variants.Add("0020" + withoutZero);
            variants.Add("20" + withoutZero);
        }

        var raw = phone!.Trim();
        if (!variants.Contains(raw))
            variants.Add(raw);

        return variants;
    }

    private static char ToLatinDigit(char c) => c switch
    {
        >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
        >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
        _ => c
    };
}
