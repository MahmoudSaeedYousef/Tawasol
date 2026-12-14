namespace Tawasol.Application.DTOs.Donations;

// رد «تابع تبرعك»: تبرع واحد بيتقرأ بالكود المرجعي.
//
// مفيش أي بيانات شخصية هنا عن قصد: لا اسم ولا رقم ولا معرّف متبرع ولا بصمة
// جهاز. الكود نفسه هو المفتاح، وأي حد معاه الكود بيشوف حالة التبرع وبس —
// واللي بيعرضه للتخمين إنه قصير، فالحماية على مستوى الـendpoint (rate limit).
public record DonationTrackingDto(
    string ReferenceCode,
    string Status,
    string Type,
    decimal Amount,
    string Purpose,
    Guid? CaseId,
    string? CaseTitle,
    Guid? CaseItemId,
    DateTime CreatedAt,
    bool HasReceipt,
    string? RejectionReason,
    DateTime? ConfirmDeadline,
    int? HoursLeftToConfirm,
    bool CanUploadReceipt);
