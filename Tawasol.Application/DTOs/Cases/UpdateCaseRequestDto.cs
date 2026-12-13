namespace Tawasol.Application.DTOs.Cases;

// تعديل الحالة من شاشة الحكيم: كل حقل اختياري، واللي يتبعت بس هو اللي بيتعدل.
// {title} لوحده يعدّل العنوان زي الأول، و{description} لوحده يعدّل الوصف.
public record UpdateCaseRequestDto(string? Title = null, string? Description = null);
