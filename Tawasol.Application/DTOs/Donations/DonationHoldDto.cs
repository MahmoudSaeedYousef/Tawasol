namespace Tawasol.Application.DTOs.Donations;

// رد إنشاء/تمديد حجز مبلغ: عقد ثابت مع الموبايل، الحقول camelCase.
// remainingAmount = الهدف ناقص المحصّل والتعهدات المستنية مراجعة الحكيم
// (من غير الحجوزات)، وheldAmount مجموع الحجوزات الحية، وavailableAmount
// هو اللي يقدر متبرع جديد يحجز منه دلوقتي. مفيش أي أسماء أو هويات.
public record DonationHoldDto(
    Guid HoldId,
    Guid CaseId,
    decimal Amount,
    DateTime ExpiresAtUtc,
    decimal RemainingAmount,
    decimal HeldAmount,
    decimal AvailableAmount,
    int ActiveDonorsCount,
    int ExtensionsUsed,
    int MaxExtensions);

// حضور المتبرعين على حالة، مجهول عدداً بس: كام واحد بيحوّل دلوقتي
// وكام لسه متاح، من غير أي اسم أو معرّف لأي حد.
public record DonationPresenceDto(
    Guid CaseId,
    decimal RemainingAmount,
    decimal HeldAmount,
    decimal AvailableAmount,
    int ActiveDonorsCount);
