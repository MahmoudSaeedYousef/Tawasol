namespace Tawasol.Application.DTOs.Donations;

public class MyPledgeDto
{
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid? CaseItemId { get; set; } // ⚡ ضيف ده هنا nullable
    public string CaseTitle { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty; 
    public int Quantity { get; set; }
    public decimal? Amount { get; set; }  // ⚡ ضيف ده هنا nullable للمادي
    public string Status { get; set; } = string.Empty; 
    public DateTime CreatedAt { get; set; }
}