using Tawasol.Domain.Exceptions;

namespace Tawasol.Application.Common.Uploads;

// خدمة الملفات بترفض بجملتين إنجليزي (امتداد مش مسموح، ومحتوى مش مطابق للامتداد)،
// وهنا بنترجمهم لعربي. رسايل الحجم أصلاً عربية وبترجع زي ما هي.
// مكان واحد للترجمة عشان الإيصال وإثبات التعهد يردوا بنفس الكلام.
public static class UploadErrors
{
    public const string UnsupportedFile = "الملف لازم يكون صورة (JPG أو PNG) أو PDF.";
    public const string BrokenFile = "الملف مش صورة أو PDF سليم.";
    public const string UnknownContent = "محتوى الملف مش صورة JPG/PNG ولا PDF.";

    public static string ToArabic(DomainException exception)
    {
        var message = exception.Message ?? string.Empty;

        // البصمة مش معروفة: مش صورة ولا PDF
        if (message.StartsWith("Unsupported file content", StringComparison.OrdinalIgnoreCase))
            return UnknownContent;

        if (message.StartsWith("Invalid file extension", StringComparison.OrdinalIgnoreCase))
            return UnsupportedFile;

        if (message.StartsWith("File content does not match", StringComparison.OrdinalIgnoreCase))
            return BrokenFile;

        return message;
    }
}
