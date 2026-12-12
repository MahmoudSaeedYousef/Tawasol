namespace Tawasol.Application.Interfaces.Services;

// نتيجة حفظ ملف بعد فحص بصمته: المسار المحفوظ ونوع المحتوى الحقيقي
// (مش النوع اللي العميل بعته).
public record SavedFile(string Path, string ContentType);
