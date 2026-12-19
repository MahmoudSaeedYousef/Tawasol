namespace Tawasol.Application.DTOs.Donations;

// تعهد عيني مستني قرار الحكيم، مع كل اللي شاشته محتاجاه عشان يقرر
public class PendingPledgeDto
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid CaseItemId { get; set; }
    public string CaseTitle { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Condition { get; set; } = string.Empty;
    public string? EvidencePhotoUrl { get; set; }
    public Guid DonorId { get; set; }
    public string DonorName { get; set; } = string.Empty;
    // الحكيم بيشوف الاسم الحقيقي دايماً، والعلم ده للعرض بس
    public bool IsAnonymous { get; set; }
    public int ItemTargetAmount { get; set; }
    public int ItemPledgedAmount { get; set; }
    public int ItemRemainingAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    // مهمل للتوافق ودايمًا صفر: مفيش إلغاء تلقائي للتعهد المعلّق
    public int HoursLeftBeforeAutoCancel { get; set; }
}
