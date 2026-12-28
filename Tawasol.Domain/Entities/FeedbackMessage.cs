using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

// رسالة «شكوى أو اقتراح» (قرار محمود 2026-12-28): استقبال بس.
// الزائر أو المستخدم العادي يبعت، والرسالة توصل لقائمة الحكيم بس
// (رسائل حساسة، ما بتتنشرش وما بتظهرش لحد غيره). مفيش كود متابعة
// للرسالة، ومفيش محادثة ولا رد من جوه التطبيق: أي تواصل بعد كده
// بمبادرة الإدارة بره التطبيق، وعشان كده رقم التواصل اختياري
// والمجهول مسموح، وحتى لو الباعث مسجل دخوله ما بنربطش الرسالة
// بحسابه. كود متابعة التبرع اختياري وبيتخزن نصاً زي ما اتكتب
// عشان الحكيم يراجع بنفسه، من غير تحقق من وجود التبرع ولا ربط
// بيه، فمفيش أي بيانات تبرع بتتسرب من المسار ده.
// هاش عنوان الشبكة تقني بس، لحد الإرسال اليومي، ومش بيظهر في
// أي رد ولا شاشة (نفس نمط بصمة تبرع الضيف).
public class FeedbackMessage
{
    public const int MaxMessageLength = 2000;
    public const int MaxDonationTrackingCodeLength = 50;

    public Guid Id { get; private set; }
    public FeedbackMessageType Type { get; private set; }
    public string Message { get; private set; } = string.Empty;

    // رقم تواصل اختياري بصيغته الموحدة (01xxxxxxxxx) لو اتبعت
    public string? ContactPhone { get; private set; }

    // كود متابعة تبرع اختياري، نص حر قصير من غير أي تحقق أو ربط
    public string? DonationTrackingCode { get; private set; }

    public FeedbackMessageStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // آخر تغيير حالة عند الحكيم: امتى ومين، للمراجعة الداخلية بس.
    // من غير FK عشان حذف حساب الحكيم ما يمسحش تاريخ الرسالة.
    public DateTime? StatusUpdatedAt { get; private set; }
    public Guid? StatusUpdatedByUserId { get; private set; }

    // هاش SHA-256 لعنوان الشبكة (64 حرف hex)، لحد الإرسال بس
    public string? IpHash { get; private set; }

    private FeedbackMessage() { }

    public FeedbackMessage(
        FeedbackMessageType type,
        string message,
        string? contactPhone,
        string? donationTrackingCode,
        string? ipHash,
        DateTime createdAtUtc)
    {
        if (!Enum.IsDefined(type))
            throw new DomainException("نوع الرسالة مش معروف.");
        if (string.IsNullOrWhiteSpace(message))
            throw new DomainException("اكتب رسالتك الأول.");
        if (message.Trim().Length > MaxMessageLength)
            throw new DomainException("الرسالة طويلة. اختصرها شوية وحاول تاني.");

        Id = Guid.NewGuid();
        Type = type;
        Message = message.Trim();
        ContactPhone = string.IsNullOrWhiteSpace(contactPhone) ? null : contactPhone.Trim();
        DonationTrackingCode = string.IsNullOrWhiteSpace(donationTrackingCode)
            ? null
            : donationTrackingCode.Trim();
        Status = FeedbackMessageStatus.New;
        CreatedAt = createdAtUtc;
        IpHash = string.IsNullOrWhiteSpace(ipHash) ? null : ipHash.Trim();
    }

    // تغيير الحالة عند الحكيم (جديد / اتشاف / خلص) بأي اتجاه:
    // دي قائمة إدارة بسيطة، مش سير عمل مقفول بترتيب إجباري.
    public void ChangeStatus(FeedbackMessageStatus status, Guid actorId, DateTime nowUtc)
    {
        if (!Enum.IsDefined(status))
            throw new DomainException("حالة الرسالة مش معروفة.");

        Status = status;
        StatusUpdatedAt = nowUtc;
        StatusUpdatedByUserId = actorId;
    }
}
