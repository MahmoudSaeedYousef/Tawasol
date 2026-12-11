namespace Tawasol.Application.DTOs.Donations;

/// <summary>
/// ملخص تبرعات المستخدم بالغرض لشاشة «أثري».
/// Purposes دايماً فيها ٤ عناصر بالترتيب: زكاة مال، زكاة فطر، صدقة، تشغيل المنصة.
/// كل الإجماليات تحت للتبرعات المؤكدة بس (المعلقة في حقولها لوحدها).
/// </summary>
public class MyDonationSummaryDto
{
    public List<DonationPurposeSummaryDto> Purposes { get; set; } = [];

    /// <summary>إجمالي الزكاة = زكاة مال + زكاة فطر.</summary>
    public decimal ZakatTotal { get; set; }

    public decimal SadaqaTotal { get; set; }

    public decimal PlatformOperationsTotal { get; set; }

    /// <summary>إجمالي كل التبرعات المؤكدة (زكاة + صدقة + تشغيل).</summary>
    public decimal GrandTotal { get; set; }

    /// <summary>عدد كل التبرعات المؤكدة.</summary>
    public int DonationsCount { get; set; }

    /// <summary>عدد كل التبرعات اللي لسه مستنية اعتماد.</summary>
    public int PendingCount { get; set; }
}
