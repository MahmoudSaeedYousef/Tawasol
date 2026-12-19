namespace Tawasol.Application.DTOs.Donations;

// رد «تابع تبرعك»: تبرع واحد بيتقرأ بالكود المرجعي.
//
// مفيش أي بيانات شخصية هنا عن قصد: لا اسم ولا رقم ولا معرّف متبرع ولا بصمة
// جهاز. الكود نفسه هو المفتاح، وأي حد معاه الكود بيشوف حالة التبرع وبس —
// واللي بيعرضه للتخمين إنه قصير، فالحماية على مستوى الـendpoint (rate limit).
public record DonationTrackingDto(
    string ReferenceCode,
    // معرّف التبرع: التطبيق بيستخدمه مع كود التبرع في رفع الإيصال، ومش بيظهر
    // لحد تاني — اللي معاه الكود هو اللي بيشوف الرد ده.
    Guid DonationId,
    string Status,
    string Type,
    decimal Amount,
    // التعهد العيني: الكمية واسم البند. null في التبرع المالي.
    // (بتتملى من B-06 لما التعهد العيني ياخد كود مرجعي زي باقي التبرعات.)
    int? Quantity,
    string? ItemName,
    string Purpose,
    Guid? CaseId,
    string? CaseTitle,
    Guid? CaseItemId,
    DateTime CreatedAt,
    bool HasReceipt,
    string? RejectionReason,
    DateTime? ConfirmDeadline,
    int? HoursLeftToConfirm,
    bool CanUploadReceipt,
    // الفائض بيتتابع بنفس الكود: هل الدفعة فائض مستني قرار،
    // وسببه ومصيره واختياراته (تحويل لحالة تانية أو استرداد).
    bool IsSurplus = false,
    string? SurplusReason = null,
    string? SurplusResolution = null,
    string[]? SurplusOptions = null,
    Guid? SurplusIntendedCaseId = null,
    // متابعة طلب محتاج اختيار المتبرع بنفس الكود: هل لسه محتاج
    // اختيار، وسبب عدم التسجيل على الحالة، والحالة المقصودة
    // بعنوانها، وقناة الدفع، ونتيجة الطلب الحالية.
    bool NeedsDonorChoice = false,
    string? ReasonCode = null,
    string? SurplusIntendedCaseTitle = null,
    string? TransferMethodKind = null,
    // PendingHakimConfirmation / AwaitingDonorChoice /
    // SuspendedAwaitingAttachments / اسم الحسم
    string Outcome = "",
    // تعليق عملية الدفع لنقص مرفقات: الناقص ومهلة الإكمال،
    // والرفع الجديد بالكود بيكملها ويرجعها للحكيم
    bool IsSuspended = false,
    string? SuspensionReason = null,
    DateTime? CompletionDeadlineUtc = null,
    bool IsSuspensionOverdue = false);
