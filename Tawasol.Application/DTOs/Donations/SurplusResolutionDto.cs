namespace Tawasol.Application.DTOs.Donations;

// رد حسم الفائض (تحويل لحالة تانية / طلب استرداد / تأكيد استرداد):
// نفس كود الدفع والإيصال، والحالة الجديدة لو اتحوّل، ومصير الفائض
// الحالي عشان الموبايل يعرض الحالة الصح من غير تخمين.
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
    // الحالة اللي الفائض اتحوّل لها (null لو لسه ما اتحوّلش)
    Guid? CaseId,
    string? CaseTitle,
    DateTime? SurplusRefundRequestedAtUtc,
    DateTime? SurplusResolvedAtUtc,
    // الاختيارات اللي لسه متاحة (فاضية بعد الحسم النهائي)
    string[] SurplusOptions);
