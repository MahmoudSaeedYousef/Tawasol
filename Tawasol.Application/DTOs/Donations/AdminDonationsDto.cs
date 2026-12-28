namespace Tawasol.Application.DTOs.Donations;

/// <summary>
/// صفحة تبرعات الحكيم (GET /api/donations/admin): قائمة شاملة للتبرعات
/// المالية، على حالة أو عامة، مع بحث وفلترة وترقيم صفحات.
/// الشكل ده عقد ثابت مع الموبايل، وأسماء الحقول بتطلع camelCase زي ما هي:
/// items / page / pageSize / totalCount / summary.
/// </summary>
public class AdminDonationsDto
{
    public List<AdminDonationItemDto> Items { get; set; } = [];
    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>عدد التبرعات اللي طابقت الفلتر والبحث، قبل ترقيم الصفحات.</summary>
    public int TotalCount { get; set; }

    /// <summary>ملخص على كل التبرعات المالية، مش على الفلتر الحالي.</summary>
    public AdminDonationsSummaryDto Summary { get; set; } = new();
}

/// <summary>
/// تبرع مالي واحد في قائمة الحكيم. Purpose وStatus بييجوا بالاسم زي ما هما
/// في الـ enum. CaseId وCaseTitle بـ null معناهم تبرع عام من غير حالة.
/// DonorName للضيف «تبرع ضيف» (مالوش اسم أصلاً) والكود المرجعي هو المطابقة.
/// ExpiresAt هي مهلة تأكيد التحويل، وRejectReason سبب الرفض لو اترفض.
/// </summary>
public class AdminDonationItemDto
{
    public Guid Id { get; set; }
    public decimal Amount { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public Guid? CaseId { get; set; }
    public string? CaseTitle { get; set; }
    public string DonorName { get; set; } = string.Empty;
    public bool IsAnonymous { get; set; }
    public bool IsGuest { get; set; }
    public string? ReferenceCode { get; set; }
    public string? ReceiptUrl { get; set; }
    public string? ReceiptContentType { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? RejectReason { get; set; }

    // قناة الدفع اللي المتبرع اختارها قبل التحويل: المعرّف ونوعها snapshot
    // وقت التبرع. null = تبرع قديم من غير اختيار قناة.
    public Guid? TransferMethodId { get; set; }
    public string? TransferMethodKind { get; set; }

    // فائض مستني قرار الحكيم (CaseId بـnull والحالة المقصودة هنا)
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
    // طلب دفع محتاج اختيار المتبرع: بحث الحكيم بالكود بيلاقيه
    // وبيبين إنه لسه محتاج اختيار وسبب عدم تسجيله على الحالة
    // المقصودة، من غير ما يخمّن من IsSurplus/SurplusReason.
    public bool NeedsDonorChoice { get; set; }
    public string? ReasonCode { get; set; }
    // PendingHakimConfirmation / AwaitingDonorChoice / اسم الحسم
    public string Outcome { get; set; } = string.Empty;
    public string? TransferMethodNumber { get; set; }
    public string? TransferMethodRecipientName { get; set; }
    public string? TransferMethodNoteInstruction { get; set; }
    public string? TransferMethodPaymentLink { get; set; }

    // تعليق عملية الدفع لنقص مرفقات (الحالة Pending والمبلغ محجوز)
    public bool IsSuspended { get; set; }
    public string? SuspensionReason { get; set; }
    public DateTime? CompletionDeadlineUtc { get; set; }
    public bool IsSuspensionOverdue { get; set; }

    // حساب المتبرع اتحذف والطلب لسه معلّق: حسم الحكيم مطلوب
    public bool NeedsHakimSettlement { get; set; }
    public DateTime? DonorDeletedAtUtc { get; set; }
}

/// <summary>
/// ملخص صفحة التبرعات: المعلّق والمؤكد على كل التبرعات المالية،
/// وتفصيلهم بالغرض (٦ أغراض دايماً، حتى لو أصفار).
/// </summary>
public class AdminDonationsSummaryDto
{
    public int PendingCount { get; set; }
    public decimal PendingTotal { get; set; }
    public decimal VerifiedTotal { get; set; }
    public List<AdminDonationPurposeSummaryDto> ByPurpose { get; set; } = [];
}

/// <summary>المعلّق والمؤكد لغرض واحد في ملخص صفحة التبرعات.</summary>
public class AdminDonationPurposeSummaryDto
{
    public string Purpose { get; set; } = string.Empty;
    public int PendingCount { get; set; }
    public decimal PendingTotal { get; set; }
    public int VerifiedCount { get; set; }
    public decimal VerifiedTotal { get; set; }
}
