namespace Tawasol.Domain.ValueObjects;

// ملخص اللي هيتشال لو المستخدم اتحذف نهائي: أرقام للمعاينة، ومسارات الملفات
// اللي بتتشال من الديسك بعد ما الحذف ينجح. بيتبني من غير أي حذف.
public record UserDeletionPlan(
    Guid UserId,
    string FullName,
    // حالات أنشأها المستخدم
    int Cases,
    int CaseAttachments,
    int VerificationReports,
    // تبرعات المستخدم نفسه (على حالات أو على الصندوق العام)
    int Donations,
    // تبرعات ناس تانية على حالات المستخدم (بتتشال مع الحالة)
    int DonationsOnOwnCases,
    int InKindDonations,
    int Notifications,
    int PointsTransactions,
    int RefreshTokens,
    // حالات ناس تانية عليها تبرعات من المستخدم: أرقامها هتتعدل بعد الحذف
    int OtherCasesAffected,
    IReadOnlyList<string> FilePaths)
{
    public int TotalDonations => Donations + DonationsOnOwnCases;
    // الملفات المميزة بس: نفس المسار ممكن يتكرر أكتر من مرة في الخطة
    public int FilesToDelete => FilePaths.Distinct(StringComparer.OrdinalIgnoreCase).Count();
}
