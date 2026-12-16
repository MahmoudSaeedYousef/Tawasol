namespace Tawasol.Application.DTOs.Cases;

// تصنيف المرفق المطلوب: "Display" (صورة عرض) أو "Evidence" (مستند إثبات).
public class SetCaseAttachmentKindRequestDto
{
    public string Kind { get; set; } = string.Empty;
}
