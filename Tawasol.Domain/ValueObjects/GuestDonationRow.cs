using Tawasol.Domain.Entities;

namespace Tawasol.Domain.ValueObjects;

// سطر في «أثري» للزائر: التبرع نفسه، واسم الحالة لو التبرع على حالة
// (null = تبرع عام للصندوق العام).
public record GuestDonationRow(
    Donation Donation, string? CaseTitle,
    // عنوان الحالة المقصودة أصلاً لو الطلب محتاج اختيار المتبرع
    string? SurplusIntendedCaseTitle = null);
