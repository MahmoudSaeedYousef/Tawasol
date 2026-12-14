using System.Security.Cryptography;

namespace Tawasol.Domain.ValueObjects;

// الكود المرجعي للتبرع (ضيف أو مسجل): قصير، بيتكتب بالإيد، وبيتقال للمتبرع
// بعد التبرع عشان الحكيم يطابق بيه التحويل البنكي، وعشان المتبرع يرجع بيه
// للمنصة يتابع تبرعه. اسم الكلاس فضل زي ما هو عشان التغيير ما يوصلش
// للـmigrations والكونفيج.
// الحروف المستخدمة من غير 0/O و1/I عشان مايتلخبطوش في الكتابة أو التليفون.
public static class GuestReferenceCode
{
    public const int Length = 6;
    public const int MaxLength = 8;

    // ٣٢ حرف: أرقام وحروف إنجليزي، من غير 0 و1 وO وI
    public const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    public static string Generate()
    {
        var chars = new char[Length];

        for (var i = 0; i < Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];

        return new string(chars);
    }

    // الكود لازم يكون من ٦ لـ ٨ حروف من نفس الأبجدية، والحروف الصغيرة بتتحول لكبيرة
    public static bool IsValid(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;

        var normalized = code.Trim().ToUpperInvariant();

        return normalized.Length is >= Length and <= MaxLength
            && normalized.All(c => Alphabet.Contains(c, StringComparison.Ordinal));
    }

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();
}
