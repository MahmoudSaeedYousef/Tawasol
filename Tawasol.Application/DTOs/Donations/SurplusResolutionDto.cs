namespace Tawasol.Application.DTOs.Donations;

// رد حسم طلب دفع محتاج اختيار المتبرع (تحويل لحالة تانية مشابهة /
// طلب استرداد / تأكيد استرداد): نفس الكود المرجعي والإيصال، والحالة
// الجديدة لو اتحوّل، ومصير الطلب الحالي وبيانات شاشة النجاح
// (مبلغ/غرض/قناة/حالة طلب/متابعة بالكود) عشان الموبايل يعرض
// الحالة الصح من غير تخمين. الحقول الجديدة إضافة على العقد الحالي.
public record SurplusResolutionDto(
    Guid DonationId,
    string? PaymentCode,
    decimal Amount,
    bool IsSurplus,
    string? SurplusReason,
    // PendingDecision / Redirected / RefundRequested / Refunded /
    // AcceptedByHakim / RejectedByHakim
    string SurplusResolution,
    Guid? SurplusIntendedCaseId,
    // الحالة اللي الطلب اتحوّل لها (null لو لسه ما اتحوّلش)
    Guid? CaseId,
    string? CaseTitle,
    DateTime? SurplusRefundRequestedAtUtc,
    DateTime? SurplusResolvedAtUtc,
    // الاختيارات اللي لسه متاحة (فاضية بعد الحسم النهائي)
    string[] SurplusOptions,
    // بيانات شاشة النجاح/المتابعة
    string Status = "",
    // PendingHakimConfirmation بعد التحويل لحالة جديدة،
    // AwaitingDonorChoice طول ما هو محتاج اختيار، واسم الحسم
    // النهائي (Refunded/RejectedByHakim/...) بعد ما يتقفل
    string Outcome = "",
    bool NeedsDonorChoice = false,
    string? ReasonCode = null,
    string Purpose = "",
    Guid? TransferMethodId = null,
    string? TransferMethodKind = null,
    bool HasReceipt = false,
    DateTime CreatedAt = default,
    string? ReferenceCode = null,
    string? TrackingCode = null,
    string? TrackingPath = null);
