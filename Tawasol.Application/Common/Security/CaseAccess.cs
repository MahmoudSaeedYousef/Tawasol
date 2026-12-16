using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Common.Security;

// قواعد رؤية الحالة وصلاحية تغيير حالتها حسب الدور.
// مفيش حقل تكليف للباحث في الكيان، فنطاقه معرّف بمراحل البحث + أي حالة كتب عليها تقرير ميداني.
public static class CaseAccess
{
    // كود خطأ ثابت، عشان الـ endpoint يحوّله لـ 403 بدل 200
    public const string ForbiddenError = "FORBIDDEN";

    public const string HakimRole = "Hakim";
    public const string ResearcherRole = "Researcher";

    // بيشوفها أي حد، حتى الزائر
    public static readonly CaseStatus[] PublicStatuses =
    {
        CaseStatus.Published,
        CaseStatus.Fulfilled
    };

    // الحالة المفتوحة (لحد إنشاء الحالات، قرار 2026-12-16): لسه ما
    // اتحسمتش — في المراجعة/البحث أو منشورة وبتجمع. المكتملة
    // والمرفوضة محسومتان ومش داخلتين. المعلّقة على الهوية داخلة:
    // هي حالة حقيقية مستنية قرار، فبتتحسب على صاحبها.
    public static readonly CaseStatus[] OpenStatuses =
    {
        CaseStatus.Pending,
        CaseStatus.NeedsResearch,
        CaseStatus.Researched,
        CaseStatus.UnableToResearch,
        CaseStatus.Published
    };

    public static bool IsOpen(CaseStatus status) => OpenStatuses.Contains(status);

    // نطاق عمل الباحث: مراحل البحث
    public static readonly CaseStatus[] ResearchStatuses =
    {
        CaseStatus.Pending,
        CaseStatus.NeedsResearch,
        CaseStatus.Researched,
        CaseStatus.UnableToResearch
    };

    public static bool IsHakim(string? role) =>
        string.Equals(role, HakimRole, StringComparison.OrdinalIgnoreCase);

    public static bool IsResearcher(string? role) =>
        string.Equals(role, ResearcherRole, StringComparison.OrdinalIgnoreCase);

    // هل الدور ده يشوف حالات بالـ status ده أصلاً (للفلترة في القوائم)
    public static bool CanViewStatus(CaseStatus status, string? role) =>
        IsHakim(role)
        || PublicStatuses.Contains(status)
        || (IsResearcher(role) && ResearchStatuses.Contains(status));

    // هل المستخدم ده يشوف الحالة دي بعينها
    public static bool CanView(Case @case, Guid? userId, string? role)
    {
        if (IsHakim(role)) return true;
        if (userId.HasValue && @case.CreatedBy == userId.Value) return true;

        // الحالة اللي صاحبها لسه هويته ما اتأكدتش: صاحبها والحكيم بس، حتى لو
        // حالتها Published. القاعدة دي قبل فحص المرحلة عشان ماتتسرّبش لأي حد.
        if (@case.IsAwaitingIdentity) return false;

        if (PublicStatuses.Contains(@case.Status)) return true;
        if (!IsResearcher(role)) return false;
        if (ResearchStatuses.Contains(@case.Status)) return true;

        return userId.HasValue && @case.VerificationReports.Any(r => r.ResearcherId == userId.Value);
    }

    // الحكيم: كل الانتقالات. الباحث: NeedsResearch → UnableToResearch وبس.
    // Fulfilled مستثنى عن قصد: الحالة بتتكمل على السيرفر وقت تأكيد التبرع أو
    // تأكيد الاستلام، مش بطلب من التطبيق، فمفيش أي مسار بيكمّل حالة من برّه.
    public static bool CanChangeStatus(string? role, CaseStatus current, CaseStatus next) =>
        (IsHakim(role) && next != CaseStatus.Fulfilled)
        || (IsResearcher(role) && current == CaseStatus.NeedsResearch && next == CaseStatus.UnableToResearch);
}
