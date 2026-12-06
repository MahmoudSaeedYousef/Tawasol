using Tawasol.Domain.Enums;

namespace Tawasol.Application.DTOs.Cases;

public record CaseItemDto(
    Guid Id,
    string Name,
    string Description,
    string Type,
    
    // 🚀 التعديل الإستراتيجي: تحويل النوع لـ int صريح ومطابق للمعمارية الجديدة
    int TargetAmount,      // الكمية الكلية المطلوبة
    int PledgedAmount,     // الكمية المتعهد بها حالياً
    int FulfilledAmount,   // الكمية التي تم تسليمها فعلياً للمستفيد
    
    string Status
);

public class DonationDto
{
    public Guid Id { get; set; }
    public Guid DonorId { get; set; }
    public string DonorName { get; set; } = string.Empty;
    public DonationType Type { get; set; }
    public DonationStatus Status { get; set; }
    public decimal? Amount { get; set; }
    public Guid? CaseId { get; set; }
    public Guid? CaseItemId { get; set; }
    public Guid? WalletId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? ProofPictureUrl { get; set; }
}