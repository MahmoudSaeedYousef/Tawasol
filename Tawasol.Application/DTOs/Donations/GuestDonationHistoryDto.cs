namespace Tawasol.Application.DTOs.Donations;

// تبرع واحد في «أثري» للزائر. مفيش أي بيانات شخصية، ولا مسار إيصال.
public record GuestDonationHistoryItemDto(
    Guid Id,
    string? ReferenceCode,
    decimal Amount,
    DateTime CreatedAt,
    string Status,
    Guid? CaseId,
    string? CaseTitle,
    string? RejectionReason,
    string? Purpose = null);

// ملخص الأثر: المؤكد هو اللي اتحسب فعلًا، والمعلّق لسه مستني الحكيم.
public record GuestDonationHistoryDto(
    decimal TotalAmount,
    decimal PendingAmount,
    int Count,
    int PendingCount,
    int VerifiedCount,
    int RejectedCount,
    List<GuestDonationHistoryItemDto> Donations);
