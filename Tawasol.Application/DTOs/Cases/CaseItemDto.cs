using Tawasol.Domain.Enums;

namespace Tawasol.Application.DTOs.Cases;

public record CaseItemDto(
    Guid Id,
    string Name,
    string Description,
    string Type,
    
    // 🚀 التعديل الإستراتيجي: تحويل النوع لـ int صريح ومطابق للمعمارية الجديدة
    int TargetAmount,      // الكمية الكلية المطلوبة
    int PledgedAmount,     // المحجوز الكلي بالمقبول (بيضم المسلّم)
    int FulfilledAmount,   // الكمية التي تم تسليمها فعلياً للمستفيد

    string Status,

    // أرقام شريط التقدم بلونين، صريحة عشان الواجهة ما تحسبش:
    // ReservedAmount = محجوز بمقبول ولسه ما اتسلمش (Pledged - Fulfilled)
    // RemainingAmount = المفتوح لتعهدات جديدة (Target - Pledged)
    int ReservedAmount = 0,
    int RemainingAmount = 0
);

public class DonationDto
{
    public Guid Id { get; set; }
    // null = تبرع ضيف من غير حساب
    public Guid? DonorId { get; set; }
    // تبرع ضيف: مجهول ومش بيدخل في المتعهد بيه ولا عدد المتبرعين قبل تأكيد الحكيم
    public bool IsGuestDonation { get; set; }
    // الاسم الجاهز للعرض: الحقيقي للحكيم ولصاحب التبرع، والنص البديل لغيرهما
    public string DonorName { get; set; } = string.Empty;
    // هل المتبرع فعّل إخفاء هويته؟ (عشان الشاشة تعرض «تبرع جديد بـ» بالشكل الصح)
    public bool IsAnonymous { get; set; }
    public DonationType Type { get; set; }
    public DonationStatus Status { get; set; }
    public decimal? Amount { get; set; }

    // إيصال التحويل اللي المتبرع رفعه (اختياري). الحكيم بس هو اللي بيشوفه
    // في قايمة تبرعات الحالة، والملف نفسه مبيتفتحش غير للحكيم ولصاحب التبرع.
    public string? ReceiptUrl { get; set; }
    public string? ReceiptContentType { get; set; }

    public Guid? CaseId { get; set; }
    public Guid? CaseItemId { get; set; }
    public Guid? WalletId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? ProofPictureUrl { get; set; }
}