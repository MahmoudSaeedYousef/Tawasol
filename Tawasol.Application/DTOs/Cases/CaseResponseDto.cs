using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.DTOs.Cases;

public class CaseResponseDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal TargetAmount { get; set; }
    public decimal CollectedAmount { get; set; }

    /// <summary>المتعهد بيه: فلوس متوقع وصولها ولسه الحكيم مأكدهاش (مش داخلة في المستلم).</summary>
    public decimal PledgedAmount { get; set; }

    /// <summary>المتبقي للتعهد = الهدف ناقص المتعهد بيه.</summary>
    public decimal RemainingToPledge { get; set; }

    /// <summary>الحالة غطّت هدفها بالتعهدات ولسه مستنية تأكيد الحكيم على التحويلات.</summary>
    public bool IsAwaitingConfirmation { get; set; }

    /// <summary>0 أو null = عادية، 1-4 = مستعجلة (1 أعلى).</summary>
    public int? Priority { get; set; }

    /// <summary>نفس معنى Priority لكن كـ bool جاهز للموبايل.</summary>
    public bool IsUrgent { get; set; }

    public string Status { get; set; } = string.Empty;
    public string CaseType { get; set; } = string.Empty;

    /// <summary>مكان الحالة: المحافظة (اختياري). null = الحالة من غير مكان.</summary>
    public string? Governorate { get; set; }

    /// <summary>مكان الحالة: القرية/المركز (اختياري). null = الحالة من غير مكان.</summary>
    public string? Village { get; set; }
    public string? RejectionReason { get; set; }
    public Dictionary<string, string> ExtraDetails { get; set; } = new();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? Deadline { get; set; }
    public DateTime? LastModifiedAt { get; set; }
    public Guid? LastModifiedBy { get; set; }
    public Guid? ApprovedBy { get; set; } 
    public DateTime? ApprovedAt { get; set; } 
    public Guid? RejectedBy { get; set; }
    public DateTime? RejectedAt { get; set; }
    public Guid? ClosedBy { get; set; }
    
    public string CreatorName { get; set; } = string.Empty;

    /// <summary>
    /// حالة تأكيد هوية صاحب الحالة (NotSubmitted/Pending/Verified/Rejected).
    /// للحكيم بس، عشان يراجع الهوية قبل ما يوافق على الحالة. null لأي حد تاني.
    /// </summary>
    public string? CreatorIdentityStatus { get; set; }
    public DateTime? ClosedAt { get; set; }

    /// <summary>وقت اكتمال الحالة. بيتملى لما الحالة تبقى Fulfilled، وبيتصفّر لو خرجت منها.</summary>
    public DateTime? FulfilledAt { get; set; }
    public Guid? DeletedBy { get; set; }
    public DateTime? DeletedAt { get; set; }
    /// <summary>
    /// روابط صور العرض بس، لأي مشاهد: مستندات الإثبات عمرها ما تدخل
    /// القايمة دي. المستندات بتظهر (للمختصين بس) في Attachments مع
    /// تصنيفها Kind = Evidence.
    /// </summary>
    public List<string> AttachmentUrls { get; set; } = [];
    public List<CaseAttachmentDto> Attachments { get; set; } = [];

    /// <summary>
    /// وسيلة تواصل المستفيد: بيانات حساسة لصاحب الحالة والباحث
    /// المسؤول والحكيم فقط، وnull لأي حد تاني (وللحالات القديمة).
    /// </summary>
    public string? BeneficiaryContact { get; set; }

    /// <summary>عنوان المستفيد: نفس حجب وسيلة التواصل بالظبط.</summary>
    public string? BeneficiaryAddress { get; set; }

    /// <summary>
    /// إقرار مقدّم الحالة بموافقة المستفيد اتسجل عند الإنشاء.
    /// للمختصين بس؛ false لغيرهم وللحالات القديمة.
    /// </summary>
    public bool ConsentAcknowledged { get; set; }

    /// <summary>
    /// الصورة اللي بتظهر للحالة من برا (الكروت والقوايم): اللي الحكيم اختارها،
    /// ولو مفيش اختيار بترجع أول صورة.
    /// </summary>
    public string? DefaultImageUrl { get; set; }
    public List<CaseItemDto> Items { get; set; } = [];

    /// <summary>مجموع المطلوب في بنود الحالة العينية.</summary>
    public int ItemsTargetAmount { get; set; }

    /// <summary>مجموع المحجوز بتعهدات مقبولة ولسه ما اتسلمش على كل البنود.</summary>
    public int ItemsReservedAmount { get; set; }

    /// <summary>مجموع المسلّم فعلياً على كل البنود.</summary>
    public int ItemsFulfilledAmount { get; set; }

    /// <summary>مجموع المفتوح لتعهدات جديدة على كل البنود.</summary>
    public int ItemsRemainingAmount { get; set; }
    public List<DonationDto> Donations { get; set; } = [];

    // عدد المتبرعين المختلفين على الحالة (مش عدد التبرعات).
    public int DonorsCount { get; set; }

    /// <summary>اسم المستفيد محجوب عن المشاهد ده.</summary>
    public bool HideName { get; set; }

    /// <summary>بيانات التواصل (الرقم والعنوان) محجوبة عن المشاهد ده.</summary>
    public bool HideContact { get; set; }

    /// <summary>هل الحالة ظاهرة للناس. false = موقوفة عن النشر والحكيم بس اللي شايفها.</summary>
    public bool IsPublished { get; set; }

    /// <summary>الحالة اتحفظت بس مستنية تأكيد هوية صاحبها: صاحبها والحكيم بس اللي بيشوفوها، ومش ظاهرة لأي حد تاني.</summary>
    public bool IsAwaitingIdentity { get; set; }

    /// <summary>ملاحظة الإقفال اللي الحكيم كتبها. للحكيم والباحث بس.</summary>
    public string? CompletionNote { get; set; }

    public List<ResearcherReportDto> VerificationReports { get; set; } = [];

}

public class CaseAttachmentDto
{
    public Guid Id { get; set; }
    public string Url { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public DateTime UploadDate { get; set; }

    /// <summary>
    /// تصنيف المرفق: Display (صورة عرض عامة) أو Evidence (مستند
    /// إثبات حساس، للمختصين بس). الافتراضي Display للتوافق.
    /// </summary>
    public string Kind { get; set; } = "Display";

    /// <summary>الصورة الافتراضية اللي بتظهر للحالة من برا.</summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// فيه نسخة أصلية محفوظة قبل الطمس. علم بس — مسار الأصل مبيتبعتش في أي
    /// رد، والحكيم بس هو اللي بيجيبها من endpoint مخصص.
    /// </summary>
    public bool HasOriginal { get; set; }
}

public class ResearcherReportDto
{
    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public Guid ResearcherId { get; private set; }
    public string FieldNotes { get; private set; }
    public bool IsUrgent { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public List<string> AttachmentUrls { get; set; } = []; 
}