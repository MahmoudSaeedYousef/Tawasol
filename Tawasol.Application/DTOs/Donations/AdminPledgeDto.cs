namespace Tawasol.Application.DTOs.Donations;

/// <summary>
/// تعهد عيني واحد في قائمة تعهدات الحكيم (GET /api/donations/admin-pledges):
/// كل التعهدات بحالاتها، مش المنتظر بس — المنتظر مكانه صفحة المراجعة.
/// الشكل ده عقد ثابت مع الموبايل والويب، وأسماء الحقول بتطلع camelCase
/// زي ما هي. Status وCondition بييجوا بالاسم زي ما هما في الـ enum.
/// الحكيم بيشوف اسم المتعهد الحقيقي دايماً، وIsAnonymous للعرض بس.
/// </summary>
public class AdminPledgeDto
{
    public Guid Id { get; set; }
    public string? ReferenceCode { get; set; }
    public Guid CaseId { get; set; }
    public Guid CaseItemId { get; set; }
    public string CaseTitle { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Condition { get; set; } = string.Empty;
    public string? EvidencePhotoUrl { get; set; }
    public Guid DonorId { get; set; }
    public string DonorName { get; set; } = string.Empty;
    public bool IsAnonymous { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? RejectionReason { get; set; }
    public string? ProofPhotoUrl { get; set; }
    public DateTime? ProofSubmittedAt { get; set; }
    public DateTime? ProofDeadline { get; set; }
    public DateTime CreatedAt { get; set; }
}
