namespace Tawasol.Domain.Enums;

// حالة حجز مبلغ التبرع المؤقت: Active بس هو اللي بيخصم من المتاح،
// وباقي الحالات تاريخية (اتحوّل لتعهد / اتلغى / انتهت مهلته).
public enum DonationHoldStatus
{
    Active,
    Converted,
    Cancelled,
    Expired
}
