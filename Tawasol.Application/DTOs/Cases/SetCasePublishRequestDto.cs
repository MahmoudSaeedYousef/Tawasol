namespace Tawasol.Application.DTOs.Cases;

/// <summary>
/// إيقاف نشر الحالة أو إرجاعه. الحالة بتفضل Status = Published،
/// والعمود IsPublished هو اللي بيحدد هل هي ظاهرة للناس ولا لأ.
/// </summary>
public record SetCasePublishRequestDto(bool IsPublished);
