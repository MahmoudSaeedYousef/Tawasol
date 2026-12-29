namespace Tawasol.Application.DTOs.Donations;

// تبرع مالي مستني قرار الحكيم: على حالة أو على الصندوق العام
public class PendingDonationDto
{
    public Guid Id { get; set; }
    // null = تبرع ضيف من غير حساب
    public Guid? DonorId { get; set; }
    public string DonorName { get; set; } = string.Empty;

    // تبرع ضيف: مجهول، والكود المرجعي هو اللي الحكيم بيطابق بيه التحويل
    public bool IsGuestDonation { get; set; }
    public string? ReferenceCode { get; set; }
    // الحكيم بيشوف الاسم الحقيقي دايماً، والعلم ده للعرض بس
    public bool IsAnonymous { get; set; }
    public decimal Amount { get; set; }
    // غرض التبرع زي ما المتبرع اختاره (زكاة/كفارة/صدقة...) عشان الحكيم
    // يعتمد وهو شايف التصنيف، مش «تبرع عام» وخلاص
    public string Purpose { get; set; } = string.Empty;
    public Guid? CaseId { get; set; }
    public string? CaseTitle { get; set; }
    public string? ProofPictureUrl { get; set; }

    // إيصال التبرع اللي المتبرع رفعه (اختياري)، عشان شاشة المراجعة تعرضه
    public string? ReceiptUrl { get; set; }
    public string? ReceiptContentType { get; set; }

    public DateTime CreatedAt { get; set; }

    // مهلة تأكيد التحويل: آخر وقت، والساعات الباقية، وهل خلصت
    public DateTime? ConfirmDeadline { get; set; }
    // null = مفيش مهلة أصلاً (طلب جديد بإيصال إجباري)، مش صفر يعني عدّت
    public int? HoursLeftToConfirm { get; set; }
    public bool IsExpired { get; set; }

    // وقت التمديد لو اتمدد (التمديد مرة واحدة)
    public DateTime? ExtendedAt { get; set; }

    // قناة الدفع اللي المتبرع اختارها قبل التحويل: المعرّف ونوعها snapshot
    // وقت التبرع، عشان الحكيم يطابق التحويل على القناة الصح.
    // null = تبرع قديم من غير اختيار قناة.
    public Guid? TransferMethodId { get; set; }
    public string? TransferMethodKind { get; set; }

    // فائض مستني قرار الحكيم: المتبرع حوّل ورفع إيصال بس المبلغ ما
    // عادش متاح على الحالة المقصودة. CaseId بـnull عشان ما يدخلش
    // في حساب الحالة، والحالة المقصودة وسبب الفائض هنا للمراجعة.
    // اعتماد الحكيم (verify) = قبوله كتبرع عام، ورفضه = قرار الرد.
    public bool IsSurplus { get; set; }
    public Guid? SurplusIntendedCaseId { get; set; }
    public string? SurplusIntendedCaseTitle { get; set; }
    public string? SurplusReason { get; set; }
    // كود الدفع على المنصة (نفس الكود المرجعي) لمطابقة الفائض
    public string? PaymentCode { get; set; }
    // مصير الفائض عند الحكيم: PendingDecision / Redirected /
    // RefundRequested / Refunded / AcceptedByHakim / RejectedByHakim.
    // IsSurplus فوق معناها لسه مستني قرار بس، ودي بتقول اتحسم إزاي.
    public string? SurplusResolution { get; set; }
    public Guid? SurplusRedirectedToCaseId { get; set; }
    public DateTime? SurplusRefundRequestedAtUtc { get; set; }
    public DateTime? SurplusResolvedAtUtc { get; set; }
    // لقطة القناة كاملة وقت التبرع: الرقم/اليوزرنيم واسم المستلم وكلمة
    // الملاحظة زي ما المتبرع شافها، حتى لو الطريقة اتغيرت بعدين.
    // طلب دفع محتاج اختيار المتبرع في طابور مراجعة الحكيم
    public bool NeedsDonorChoice { get; set; }
    public string? ReasonCode { get; set; }
    public string Outcome { get; set; } = string.Empty;
    public string? TransferMethodNumber { get; set; }
    public string? TransferMethodRecipientName { get; set; }
    public string? TransferMethodNoteInstruction { get; set; }
    public string? TransferMethodPaymentLink { get; set; }

    // تعليق عملية الدفع من الحكيم لنقص مرفقات: الحالة بتفضل
    // Pending والمبلغ محجوز، والناقص ومهلة الإكمال هنا
    public bool IsSuspended { get; set; }
    public string? SuspensionReason { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public DateTime? CompletionDeadlineUtc { get; set; }
    public bool IsSuspensionOverdue { get; set; }
    public DateTime? AttachmentsCompletedAtUtc { get; set; }

    // حساب المتبرع اتحذف والطلب لسه معلّق من غير إيصال: الحكيم
    // يحسمه بنفسه بحالة واضحة (قرار 18)
    public bool NeedsHakimSettlement { get; set; }
    public DateTime? DonorDeletedAtUtc { get; set; }
}
