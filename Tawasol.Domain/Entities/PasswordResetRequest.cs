using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

// طلب استرداد كلمة سر (قرار محمود 2026-12-19): المستخدم بيطلب من
// شاشة الدخول، الطلب بيروح للحكيم، وموافقته بتولّد رابط تعيين كلمة
// سر جديدة بمهلة 30 دقيقة واستخدام واحد. الرابط نفسه ما بيتخزنش:
// هاش SHA-256 بس، والحكيم بياخد الرابط مرة واحدة وقت الموافقة
// ويبعته للمستخدم واتساب. بعد المهلة الرابط ميت والمستخدم يعمل
// طلب جديد.
public class PasswordResetRequest
{
    public const int TokenLifetimeMinutes = 30;

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public PasswordResetRequestStatus Status { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public string? RejectionReason { get; private set; }

    // هاش الرابط بس (SHA-256 hex)، عمره ما بيكون الرابط نفسه
    public string? TokenHash { get; private set; }
    public DateTime? TokenExpiresAtUtc { get; private set; }
    public DateTime? UsedAtUtc { get; private set; }

    private PasswordResetRequest() { }

    public PasswordResetRequest(Guid userId, DateTime requestedAtUtc)
    {
        if (userId == Guid.Empty)
            throw new DomainException("صاحب طلب الاسترداد مطلوب.");

        Id = Guid.NewGuid();
        UserId = userId;
        Status = PasswordResetRequestStatus.Pending;
        RequestedAtUtc = requestedAtUtc;
    }

    public bool IsTokenExpired(DateTime nowUtc) =>
        TokenExpiresAtUtc.HasValue && nowUtc >= TokenExpiresAtUtc.Value;

    // موافقة الحكيم: الرابط بيتحسب برّه (عشوائي) وبيتخزن هاشه هنا
    // بمهلة 30 دقيقة من لحظة الموافقة.
    public void Approve(Guid reviewerId, string tokenHash, DateTime nowUtc)
    {
        if (Status != PasswordResetRequestStatus.Pending)
            throw new DomainException("طلب الاسترداد ده اتحسم قبل كده.");
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new DomainException("هاش رابط الاسترداد مطلوب.");

        Status = PasswordResetRequestStatus.Approved;
        ReviewedAtUtc = nowUtc;
        ReviewedByUserId = reviewerId;
        TokenHash = tokenHash;
        TokenExpiresAtUtc = nowUtc.AddMinutes(TokenLifetimeMinutes);
    }

    public void Reject(Guid reviewerId, string? reason, DateTime nowUtc)
    {
        if (Status != PasswordResetRequestStatus.Pending)
            throw new DomainException("طلب الاسترداد ده اتحسم قبل كده.");

        Status = PasswordResetRequestStatus.Rejected;
        ReviewedAtUtc = nowUtc;
        ReviewedByUserId = reviewerId;
        RejectionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    // استخدام الرابط مرة واحدة: بعدها الهاش بيتمسح فمفيش إعادة
    // استخدام حتى لو الرابط اتسرب بعد التعيين.
    public void MarkUsed(DateTime nowUtc)
    {
        if (Status != PasswordResetRequestStatus.Approved)
            throw new DomainException("رابط الاسترداد ده مش صالح.");
        if (IsTokenExpired(nowUtc))
            throw new DomainException("انتهت مهلة رابط تعيين كلمة السر. اعمل طلب استرداد جديد.");

        Status = PasswordResetRequestStatus.Used;
        UsedAtUtc = nowUtc;
        TokenHash = null;
    }
}
