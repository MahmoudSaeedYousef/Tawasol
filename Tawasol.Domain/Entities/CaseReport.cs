using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Entities;

// بلاغ خفيف عن أسرة محتاجة («بلّغ عن حالة»، قرار محمود 2026-12-28):
// زائر أو مستخدم عادي بيبلّغ من غير حساب ولا صور ولا مستندات،
// والبلاغ بيروح للحكيم بس يراجعه دفعة واحدة ويقرر. البلاغ مش حالة:
// مش بيتنشر، مفيش كود متابعة، ومفيش تعيين باحث أو تحويل تلقائي
// لحالة. البيانات حساسة فمش بتظهر في أي endpoint عام.
// عنوان الشبكة ما بيتخزنش خام: هاش SHA-256 بس (IpHash) لحد البلاغات
// اليومي من نفس العنوان، ومش بيظهر في أي رد حتى للحكيم.
public class CaseReport
{
    public const int MaxFamilyNameLength = 200;
    public const int MaxAreaLength = 200;
    public const int MaxNeedSummaryLength = 1000;
    public const int MaxIpHashLength = 64;

    public Guid Id { get; private set; }
    public string FamilyName { get; private set; } = string.Empty;

    // رقم التواصل بصيغته الموحدة 01xxxxxxxxx (PhoneNumber.Normalize)
    public string ContactPhone { get; private set; } = string.Empty;
    public string Area { get; private set; } = string.Empty;
    public string NeedSummary { get; private set; } = string.Empty;

    // موافقة الأسرة على التواصل: إلزامية، والبلاغ من غيرها بيترفض
    // قبل ما يوصل هنا أصلاً. بتتخزن true دايماً كإثبات إنها اتاخدت.
    public bool FamilyConsent { get; private set; }

    public CaseReportStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? StatusUpdatedAt { get; private set; }

    // هاش عنوان الشبكة بس، عمره ما بيكون العنوان نفسه
    public string? IpHash { get; private set; }

    private CaseReport() { }

    public CaseReport(
        string familyName,
        string contactPhone,
        string area,
        string needSummary,
        bool familyConsent,
        string? ipHash,
        DateTime createdAtUtc)
    {
        if (!familyConsent)
            throw new DomainException("لازم تأكد إن الأسرة موافقة إننا نتواصل معاها.");

        FamilyName = Clean(familyName, MaxFamilyNameLength, "اسم الأسرة أو الشخص مطلوب.");
        Area = Clean(area, MaxAreaLength, "العنوان أو المنطقة مطلوبة.");
        NeedSummary = Clean(needSummary, MaxNeedSummaryLength, "اكتب باختصار إيه اللي محتاجينه.");

        var normalizedPhone = PhoneNumber.Normalize(contactPhone);
        if (!PhoneNumber.IsEgyptianMobile(normalizedPhone))
            throw new DomainException("اكتب رقم موبايل مصري صحيح للتواصل.");

        Id = Guid.NewGuid();
        ContactPhone = normalizedPhone;
        FamilyConsent = true;
        Status = CaseReportStatus.New;
        CreatedAt = createdAtUtc;
        IpHash = string.IsNullOrWhiteSpace(ipHash) ? null : ipHash.Trim();
        if (IpHash is { Length: > MaxIpHashLength })
            throw new DomainException("بصمة الشبكة غير صالحة.");
    }

    // الحكيم بيحرّك البلاغ بنفسه بين الجديد والمتواصل والخالص،
    // بأي ترتيب (يرجع لورا لو احتاج). مفيش أي أثر جانبي: لا إشعار
    // ولا تحويل لحالة.
    public void ChangeStatus(CaseReportStatus status, DateTime nowUtc)
    {
        Status = status;
        StatusUpdatedAt = nowUtc;
    }

    private static string Clean(string? value, int maxLength, string requiredMessage)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            throw new DomainException(requiredMessage);
        if (trimmed.Length > maxLength)
            throw new DomainException($"النص أطول من {maxLength} حرف.");
        return trimmed;
    }
}
