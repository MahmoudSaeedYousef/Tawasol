namespace Tawasol.Domain.ValueObjects;

// نتيجة حذف حالة بكاسكيد كامل: مسارات الملفات اللي لازم تتشال من التخزين،
// وعدد الصفوف اللي اتشالت فعلاً من كل جدول.
public record CaseCascadeResult(
    IReadOnlyList<string> FilePaths,
    int Donations,
    int InKindDonations,
    int CaseItems,
    int CaseAttachments,
    int VerificationReports,
    int VerificationReportAttachments,
    int CaseEvents,
    int Notifications,
    // كانت ظاهرة للعامة قبل الحذف؟ بيقرر إشارة الحذف توصل
    // لمجموعة العامة (قوائم الزوار) ولا لأ.
    bool WasPubliclyVisible = false);
