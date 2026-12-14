namespace Tawasol.Application.DTOs.Donations;

/// <summary>
/// ملخص التبرعات لغرض واحد: المبلغ والعدد للمؤكد، والمعلق لوحده.
/// Purpose بييجي بالاسم زي ما هو في الـ enum:
/// ZakatMal / ZakatFitr / Sadaqa / PlatformOperations / Feeding / KaffaratYameen
/// </summary>
public class DonationPurposeSummaryDto
{
    public string Purpose { get; set; } = string.Empty;

    /// <summary>عدد التبرعات المؤكدة.</summary>
    public int Count { get; set; }

    /// <summary>مجموع التبرعات المؤكدة.</summary>
    public decimal Total { get; set; }

    /// <summary>عدد التبرعات اللي لسه مستنية اعتماد.</summary>
    public int PendingCount { get; set; }

    /// <summary>مجموع التبرعات اللي لسه مستنية اعتماد.</summary>
    public decimal PendingTotal { get; set; }
}
