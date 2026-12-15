using MediatR;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Holds;

// نتيجة عملية حجز: نجاح مع الحجز/الحضور، أو فشل بكود ثابت ورسالة
// عربية، ومعاه الحضور الحالي لو متاح عشان الموبايل يحدّث شاشته
// من غير طلب زيادة. الحضور دايماً مجهول: أعداد ومبالغ بس.
public record DonationHoldOutcome(
    bool IsSuccess,
    string? Code,
    string Message,
    DonationHoldDto? Hold = null,
    DonationPresenceDto? Presence = null)
{
    public static DonationHoldOutcome Ok(DonationHoldDto hold, string message) =>
        new(true, null, message, hold,
            new DonationPresenceDto(hold.CaseId, hold.RemainingAmount, hold.HeldAmount,
                hold.AvailableAmount, hold.ActiveDonorsCount));

    public static DonationHoldOutcome OkPresence(DonationPresenceDto presence, string message) =>
        new(true, null, message, null, presence);

    public static DonationHoldOutcome Fail(
        string code, string message, DonationPresenceDto? presence = null) =>
        new(false, code, message, null, presence);
}

// إنشاء حجز مبلغ على حالة قبل التحويل بره السيستم. صاحب الحجز:
// DonorId للمسجل، أو بصمة جهاز الضيف (GuestDeviceHash إجبارية للضيف،
// والبصمة الكاملة للسجل/الحد اليومي). TransferMethodId إجبارية هنا:
// الحجز عقد جديد، والقناة لازم تكون مختارة ومفعّلة قبل ما يتحجز مبلغ.
public record CreateDonationHoldCommand(
    Guid CaseId,
    decimal Amount,
    Guid? TransferMethodId,
    Guid? DonorId,
    string? GuestFingerprint,
    string? GuestDeviceHash,
    bool IsHakim = false,
    string? IdempotencyKey = null) : IRequest<DonationHoldOutcome>;

// نبضة «لسه بحوّل»: بتمدّد المهلة ضمن حد أقصى (تمديدين)، وبترجع
// نفس شكل رد الإنشاء.
public record HeartbeatDonationHoldCommand(
    Guid CaseId,
    Guid HoldId,
    Guid? DonorId,
    string? GuestDeviceHash) : IRequest<DonationHoldOutcome>;

// إلغاء فوري: المبلغ يرجع متاح في نفس اللحظة وبيتبث الحضور الجديد.
public record CancelDonationHoldCommand(
    Guid CaseId,
    Guid HoldId,
    Guid? DonorId,
    string? GuestDeviceHash) : IRequest<DonationHoldOutcome>;

// حضور مجهول على حالة: مصدر الحقيقة الاحتياطي لو SignalR وقع.
public record GetDonationPresenceQuery(
    Guid CaseId,
    bool IsHakim = false) : IRequest<DonationHoldOutcome>;
