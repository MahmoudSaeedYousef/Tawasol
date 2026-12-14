namespace Tawasol.Application.DTOs.Donations;

// الكود المرجعي لتبرع المتبرع المسجل: بيتعرض له بعد التبرع عشان يرجع بيه
// للمنصة يتابع تبرعه (نفس كود تبرع الضيف). مفيش أي بيانات تانية هنا.
public record DonationCodeDto(string ReferenceCode);
