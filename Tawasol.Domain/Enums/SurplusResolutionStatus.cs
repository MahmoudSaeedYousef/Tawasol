namespace Tawasol.Domain.Enums;

// مصير الفائض بعد تسجيله على المنصة بكود دفع: مستني قرار المتبرع/
// الحكيم، اتحوّل لحالة تانية بموافقة المتبرع، اتطلب استرداده،
// اتسترد فعلاً بره التطبيق، أو الحكيم قبله كتبرع عام / رفضه.
public enum SurplusResolutionStatus
{
    None,
    PendingDecision,
    Redirected,
    RefundRequested,
    Refunded,
    AcceptedByHakim,
    RejectedByHakim
}
