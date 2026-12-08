namespace Tawasol.Application.DTOs.Admin;

// سطر واحد من جدول اللوج زي ما بيتعرض في شاشة السجل.
// الجدول مش فيه نص حر ولا stack، فاللي بيوصل هنا هو بصمة الطلب:
// المسار والميثود والكود والدور، ومعاهم TraceId للربط بملف اللوج.
public record ErrorLogDto(
    int Id,
    DateTime TimeStamp,
    string? Level,
    string? TraceId,
    string? Path,
    string? Method,
    int? StatusCode,
    int? DurationMs,
    string? UserId,
    string? UserRole,
    string? Category);
