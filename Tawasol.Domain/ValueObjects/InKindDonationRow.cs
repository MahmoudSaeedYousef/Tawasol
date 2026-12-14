using Tawasol.Domain.Entities;

namespace Tawasol.Domain.ValueObjects;

// سطر «تابع تبرعك» للتعهد العيني: التعهد نفسه، ومعاه اسم البند والحالة اللي
// البند تابع لها — عشان الرد يتبني من قراءة واحدة.
public record InKindDonationRow(
    InKindDonation Donation,
    string? ItemName,
    Guid? CaseId,
    string? CaseTitle);
