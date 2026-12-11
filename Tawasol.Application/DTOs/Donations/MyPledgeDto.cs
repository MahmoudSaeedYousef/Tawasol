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

    // آخر وقت لازم يتأكد فيه التعهد (UTC). null لو التعهد مش مستني قرار.
    public DateTime? ConfirmDeadline { get; set; }

    // الساعات الباقية للتأكيد. null لو التعهد مش مستني قرار.
    public int? HoursLeftToConfirm { get; set; }

    // سبب الرفض. null لو التعهد مش مرفوض أو الحكيم مكنش كتب سبب.
    public string? RejectionReason { get; set; }

    // مطلوب من المتعهد يرفع صورة إثبات (التعهد مقبول ومفيش صورة لسه)
    public bool RequiresProof { get; set; }

    // آخر وقت لرفع صورة الإثبات (UTC). null لو التعهد لسه ماتقبلش.
    public DateTime? ProofDeadline { get; set; }

    // المتعهد رفع صورة الإثبات
    public bool ProofSubmitted { get; set; }

    // رابط صورة الإثبات اللي رفعها المتعهد. null لو لسه مرفعهاش.
    public string? ProofPhotoUrl { get; set; }
}