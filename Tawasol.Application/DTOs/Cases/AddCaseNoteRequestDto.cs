namespace Tawasol.Application.DTOs.Cases;

// جسم طلب إضافة ملاحظة على الحالة. Note nullable عشان لو الحقل مش مبعوت
// ترجع رسالة واضحة بدل ما الـbinding يرفض الطلب.
public record AddCaseNoteRequestDto(string? Note = null);
