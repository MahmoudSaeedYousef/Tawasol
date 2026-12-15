namespace Tawasol.Application.DTOs.Donations;

// جسم طلب تبرع الضيف: المبلغ، والحالة اختيارية.
// من غير CaseId التبرع بيبقى تبرع عام للصندوق العام.
// مفيش اسم ولا رقم ولا صورة إثبات ولا أي حقل شخصي.
public record GuestDonateRequestDto(Guid? CaseId, decimal Amount, string? Purpose = null);

// رد تبرع الضيف: الكود المرجعي اللي الضيف بيقوله للحكيم أو بيكتبه في التحويل.
public record GuestDonationResponseDto(Guid Id, string ReferenceCode, string Status);
