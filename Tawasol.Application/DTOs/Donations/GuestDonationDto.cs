namespace Tawasol.Application.DTOs.Donations;

// جسم طلب تبرع الضيف: المبلغ، والحالة اختيارية.
// من غير CaseId التبرع بيبقى تبرع عام للصندوق العام.
// مفيش اسم ولا رقم ولا صورة إثبات ولا أي حقل شخصي.
// TransferMethodId قناة الدفع المختارة قبل التحويل: إجبارية، ولازم تكون
// موجودة ومفعّلة، ولقطتها الكاملة بتتسجل على التبرع.
public record GuestDonateRequestDto(Guid? CaseId, decimal Amount, string? Purpose = null,
    Guid? TransferMethodId = null, Guid? QueueEntryId = null, bool AlreadyPaid = false);

// رد تبرع الضيف: الكود المرجعي اللي الضيف بيقوله للحكيم أو بيكتبه في التحويل،
// وكل بيانات شاشة النجاح/محتاج-اختيار: المبلغ، الحالة/الغرض، قناة
// الدفع، حالة الطلب، وبيانات المتابعة بالكود. الحقول الجديدة إضافة
// على العقد الحالي، مفيش حقل قديم اتشال أو اتغير معناه.
// Outcome: PendingHakimConfirmation = اتسجل ومستني تأكيد الحكيم،
// AwaitingDonorChoice = ما اتسجلش على الحالة المقصودة (اكتملت/حد
// دفع قبله/المبلغ أكبر من المتبقي) واتسجل على المنصة بكود ثابت
// محتاج اختيار الضيف الصريح (تحويل لحالة مشابهة أو طلب استرداد)،
// من غير أي تحويل صامت. IsSurplus/NeedsDonorChoice نفس المعنى.
public record GuestDonationResponseDto(Guid Id, string ReferenceCode, string Status,
    bool IsSurplus = false,
    string? PaymentCode = null,
    string? SurplusReason = null,
    string[]? SurplusOptions = null,
    bool IsTemporaryPendingConfirmation = true,
    // مصير الفائض الحالي والحالة المقصودة أصلاً، عشان شاشة
    // الفائض تعرض الاختيارات وتتابع الحسم بنفس الكود.
    string? SurplusResolution = null,
    Guid? SurplusIntendedCaseId = null,
    // بيانات شاشة النجاح/الاختيار
    decimal Amount = 0,
    string Outcome = "PendingHakimConfirmation",
    bool NeedsDonorChoice = false,
    // CASE_COMPLETED / CASE_NOT_OPEN / AMOUNT_EXCEEDS_AVAILABLE /
    // TURN_EXPIRED / NOT_YOUR_TURN، وnull لو اتسجل عادي
    string? ReasonCode = null,
    string Purpose = "",
    Guid? CaseId = null,
    string? CaseTitle = null,
    string? SurplusIntendedCaseTitle = null,
    Guid? TransferMethodId = null,
    string? TransferMethodKind = null,
    string? TransferMethodNumber = null,
    string? TransferMethodRecipientName = null,
    string? TransferMethodPaymentLink = null,
    bool HasReceipt = false,
    DateTime CreatedAt = default,
    DateTime? ConfirmDeadline = null,
    string? TrackingCode = null,
    string? TrackingPath = null);
