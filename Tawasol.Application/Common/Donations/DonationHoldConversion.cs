using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Common.Donations;

// قرار تأكيد تبرع على حالة في وجود حجوزات: المبلغ يدخل تعهد عادي،
// ولا يبقى فائض مستني قرار الحكيم، ولا يترفض. بيتنادى تحت قفل صف
// الحالة، فالقرار والحجز والتعهد بيتحسموا في ترانزاكشن واحدة من
// غير فجوة ولا خصم مزدوج.
public static class DonationHoldConversion
{
    public const string SurplusCaseCompleted = "CASE_COMPLETED";
    public const string SurplusCaseNotOpen = "CASE_NOT_OPEN";
    public const string SurplusAmountExceedsAvailable = "AMOUNT_EXCEEDS_AVAILABLE";
    public const string SurplusHoldExpired = "HOLD_EXPIRED";
    public const string AmountExceedsAvailableCode = "AMOUNT_EXCEEDS_AVAILABLE";
    public const string HoldInvalidCode = "HOLD_INVALID";

    public record Decision(
        bool Fits,
        bool IsSurplus,
        string? SurplusReason,
        DonationHold? ValidHold,
        bool HoldWasSupplied,
        bool ExpiredChanged,
        List<DonationHold> LiveHolds,
        DonationPresenceDto PresenceBefore);

    public static async Task<Decision> EvaluateAsync(
        IDonationHoldRepository? holdRepository,
        Case @case,
        decimal amount,
        Guid? holdId,
        Guid? donorId,
        string? guestDeviceHash,
        bool hasReceipt,
        decimal pendingPledgedAmount,
        DateTime nowUtc,
        CancellationToken ct)
    {
        var holds = holdRepository is null
            ? new List<DonationHold>()
            : await holdRepository.ListActiveByCaseAsync(@case.Id, ct);

        // المنتهي بيتحرر هنا حتى لو الجوب لسه ما وصلوش، وبيتعلّم في
        // نفس الترانزاكشن عشان الفهرس الفريد والحضور يبقوا صح.
        var expiredChanged = DonationHoldPresence.ExpireStale(holds, nowUtc);
        var live = DonationHoldPresence.Live(holds, nowUtc);
        var presence = DonationHoldPresence.From(@case, pendingPledgedAmount, live, nowUtc);

        // الحجز الصالح: موجود على نفس الحالة، بتاع نفس الشخص، ولسه حي.
        // غير كده بيتحسب حجز غيره وبيخصم من المتاح زي أي حجز.
        var validHold = holdId.HasValue
            ? live.FirstOrDefault(h => h.Id == holdId.Value
                                       && h.IsOwnedBy(donorId, guestDeviceHash))
            : null;

        var heldByOthers = live
            .Where(h => validHold is null || h.Id != validHold.Id)
            .Sum(h => h.Amount);
        var availableForMe = Math.Max(0m, presence.RemainingAmount - heldByOthers);

        var fits = @case.Status == CaseStatus.Published
                   && @case.IsPublished
                   && !@case.IsAwaitingIdentity
                   && amount <= availableForMe;

        // فائض: حوّل فعلاً ورفع إيصال، فطلبته وإيصاله ما يضيعوش حتى
        // لو الحالة اكتملت أو الحجز انتهى والمبلغ راح لغيره. من غير
        // إيصال مفيش إثبات تحويل، فالرفض العادي هو الصح.
        var isSurplus = !fits
                        && hasReceipt
                        && @case.IsPublished
                        && !@case.IsAwaitingIdentity;

        string? reason = null;
        if (isSurplus)
        {
            // الحجز المنتهي ممكن يكون اتعلّم Expired قبل التأكيد
            // (جوب أو عملية تانية)، فمش هيبقى في قائمة النشطين:
            // بنقراه بمعرّفه عشان سبب الفائض يبقى دقيق.
            var suppliedHold = holdId.HasValue
                ? holds.FirstOrDefault(h => h.Id == holdId.Value)
                  ?? (holdRepository is null
                      ? null
                      : await holdRepository.GetByIdAsync(holdId.Value, ct))
                : null;
            var suppliedHoldExpired = suppliedHold is not null
                && validHold is null
                && suppliedHold.CaseId == @case.Id
                && suppliedHold.IsOwnedBy(donorId, guestDeviceHash)
                && suppliedHold.Status == DonationHoldStatus.Expired;

            reason = @case.Status == CaseStatus.Fulfilled
                ? SurplusCaseCompleted
                : @case.Status != CaseStatus.Published
                    ? SurplusCaseNotOpen
                    : suppliedHoldExpired
                        ? SurplusHoldExpired
                        : SurplusAmountExceedsAvailable;
        }

        return new Decision(
            fits, isSurplus, reason, validHold, holdId.HasValue,
            expiredChanged, live, presence);
    }

    // الحضور بعد ما التعهد/الفائض اتسجل والحجز اتحوّل: المتعهد بيه
    // زاد بمبلغ التعهد العادي بس، والحجز المحوّل خرج من المحجوز،
    // فالمتاح ما بيتخصمش مرتين.
    public static DonationPresenceDto PresenceAfter(
        Case @case,
        decimal pendingPledgedBefore,
        decimal amount,
        Decision decision)
    {
        var pendingAfter = pendingPledgedBefore + (decision.IsSurplus ? 0m : amount);
        var liveAfter = decision.LiveHolds
            .Where(h => decision.ValidHold is null || h.Id != decision.ValidHold.Id)
            .ToList();
        return DonationHoldPresence.FromAmounts(
            @case.Id, @case.TargetAmount, @case.CollectedAmount, pendingAfter, liveAfter);
    }

    // قناة الدفع على التبرع: اللي اتبعتت مع التأكيد هي الحقيقة، ولو
    // ما اتبعتتش بنورث قناة الحجز snapshot زي ما المتبرع شافها.
    public static void ApplyTransferMethod(
        Donation donation, TransferMethod? suppliedMethod, DonationHold? validHold)
    {
        if (suppliedMethod is not null)
            donation.RecordTransferMethod(suppliedMethod);
        else if (validHold is not null)
            donation.RecordTransferMethodSnapshot(
                validHold.TransferMethodId, validHold.TransferMethodKind);
    }

    public const string SurplusMessage =
        "وصلنا إيصالك واتسجل طلبك، بس المبلغ ما عادش متاح على الحالة دي. " +
        "طلبك مستني قرار الحكيم: يقبله كتبرع عام أو يتواصل معاك للرد أو التحويل لحالة تانية بموافقتك.";

    public const string AmountExceedsAvailableMessage =
        "المبلغ أكبر من المتبقي على الحالة والمتاح دلوقتي. ممكن متبرع تاني بيحوّل " +
        "في نفس الوقت، احجز المبلغ الأول أو جرّب مبلغ أقل.";
}
