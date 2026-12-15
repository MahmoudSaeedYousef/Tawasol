using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;

namespace Tawasol.Application.Common.Donations;

// حساب حضور/متاح حالة من أرقامها الحقيقية: المتبقي بعد المحصّل
// والتعهدات المستنية، ناقص الحجوزات الحية = المتاح لمتبرع جديد.
// الحجوزات اللي مهلتها عدّت مش حية ومش بتخصم، حتى لو الجوب لسه
// ما علّمهاش Expired.
public static class DonationHoldPresence
{
    public static DonationPresenceDto From(
        Case @case, decimal pendingPledgedAmount, IEnumerable<DonationHold> holds, DateTime nowUtc)
    {
        var live = holds.Where(h => h.IsLiveAt(nowUtc)).ToList();
        return FromAmounts(@case.Id, @case.TargetAmount, @case.CollectedAmount,
            pendingPledgedAmount, live);
    }

    public static DonationPresenceDto FromAmounts(
        Guid caseId, decimal targetAmount, decimal collectedAmount,
        decimal pendingPledgedAmount, IReadOnlyCollection<DonationHold> liveHolds)
    {
        var remaining = Math.Max(0m, targetAmount - collectedAmount - pendingPledgedAmount);
        var held = liveHolds.Sum(h => h.Amount);
        return new DonationPresenceDto(
            caseId,
            remaining,
            held,
            Math.Max(0m, remaining - held),
            liveHolds.Count);
    }

    // تعليم الحجوزات المنتهية على حالة (كسولاً، تحت قفل صفها) وإرجاع
    // الحية بس. بيرجع true لو فيه حجز اتحرر فعلاً في النداء ده.
    public static bool ExpireStale(IEnumerable<DonationHold> holds, DateTime nowUtc)
    {
        var changed = false;
        foreach (var hold in holds)
            changed |= hold.ExpireIfDue(nowUtc);
        return changed;
    }

    public static List<DonationHold> Live(IEnumerable<DonationHold> holds, DateTime nowUtc) =>
        holds.Where(h => h.IsLiveAt(nowUtc)).ToList();

    // بث الحضور بعد الـcommit: طرفي دايماً، فشله ما يرجّعش عملية
    // اتحفظت، واللي فاته البث بيلاقي الحقيقة من GET presence.
    public static async Task PublishAsync(
        ICaseUpdateService caseUpdateService, DonationPresenceDto presence)
    {
        try
        {
            var task = caseUpdateService.NotifyDonationPresenceChangedAsync(presence);
            if (task is not null)
                await task;
        }
        catch
        {
            // البث طرفي: الـGET هو مصدر الحقيقة الاحتياطي
        }
    }
}
