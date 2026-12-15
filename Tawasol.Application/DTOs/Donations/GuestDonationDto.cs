namespace Tawasol.Application.DTOs.Donations;

// جسم طلب تبرع الضيف: المبلغ، والحالة اختيارية.
// من غير CaseId التبرع بيبقى تبرع عام للصندوق العام.
// مفيش اسم ولا رقم ولا صورة إثبات ولا أي حقل شخصي.
// TransferMethodId قناة الدفع المختارة قبل التحويل: إجبارية، ولازم تكون
// موجودة ومفعّلة، ولقطتها الكاملة بتتسجل على التبرع.
public record GuestDonateRequestDto(Guid? CaseId, decimal Amount, string? Purpose = null,
    Guid? TransferMethodId = null);

// رد تبرع الضيف: الكود المرجعي اللي الضيف بيقوله للحكيم أو بيكتبه في التحويل.
public record GuestDonationResponseDto(Guid Id, string ReferenceCode, string Status);
