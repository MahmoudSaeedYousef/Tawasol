namespace Tawasol.Application.DTOs.Donations;

// جسم طلب تبرع الضيف: المبلغ، والحالة اختيارية.
// من غير CaseId التبرع بيبقى تبرع عام للصندوق العام.
// مفيش اسم ولا رقم ولا صورة إثبات ولا أي حقل شخصي.
// TransferMethodId قناة الدفع المختارة قبل التحويل: إجبارية، ولازم تكون
// موجودة ومفعّلة، ولقطتها الكاملة بتتسجل على التبرع.
public record GuestDonateRequestDto(Guid? CaseId, decimal Amount, string? Purpose = null,
    Guid? TransferMethodId = null, Guid? QueueEntryId = null, bool AlreadyPaid = false);

// رد تبرع الضيف: الكود المرجعي اللي الضيف بيقوله للحكيم أو بيكتبه في التحويل.
// IsSurplus: الطلب اتسجل فائض مستني قرار الحكيم لأن المبلغ ما عادش
// متاح على الحالة، والإيصال محفوظ ومش هيضيع.
public record GuestDonationResponseDto(Guid Id, string ReferenceCode, string Status,
    bool IsSurplus = false,
    string? PaymentCode = null,
    string? SurplusReason = null,
    string[]? SurplusOptions = null,
    bool IsTemporaryPendingConfirmation = true,
    // مصير الفائض الحالي والحالة المقصودة أصلاً، عشان شاشة
    // الفائض تعرض الاختيارات وتتابع الحسم بنفس الكود.
    string? SurplusResolution = null,
    Guid? SurplusIntendedCaseId = null);
