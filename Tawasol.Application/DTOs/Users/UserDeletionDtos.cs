namespace Tawasol.Application.DTOs.Users;

// ملخص اللي هيتمسح قبل تأكيد الحذف: أرقام بس، عشان شاشة التأكيد تقول
// للحكيم بالظبط هو بيمسح إيه.
public record UserDeletionPreviewDto(
    Guid UserId,
    string FullName,
    int Cases,
    int CaseAttachments,
    int VerificationReports,
    int Donations,
    int DonationsOnOwnCases,
    int InKindDonations,
    int Notifications,
    int PointsTransactions,
    int RefreshTokens,
    int OtherCasesAffected,
    int FilesToDelete);

// نتيجة الحذف
public record DeleteUserResponseDto(
    Guid UserId,
    int Cases,
    int Donations,
    int InKindDonations,
    int Notifications,
    int PointsTransactions,
    int FilesQueued,
    int FilesDeleted,
    int FilesQueuedForRetry,
    int OtherCasesRecalculated);
