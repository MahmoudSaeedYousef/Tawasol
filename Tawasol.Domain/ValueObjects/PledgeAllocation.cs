using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Domain.ValueObjects;

// حالة توزيع الكمية المسلّمة على تعهدات البند
public enum PledgeAllocationStatus
{
    // اتوزعت بالكامل على تعهدات موجودة
    Allocated = 1,

    // مفيش تعهدات مقبولة على البند (المعلّق مش بيتحسب: القبول قبل التسليم)
    NoActivePledges = 2,

    // التعهدات المقبولة مش كافية لتغطية الكمية المسلّمة
    InsufficientQuantity = 3
}

// جزء من الكمية المسلّمة اللي بيتخصص لتعهد واحد
public record PledgeAllocationItem(InKindDonation Pledge, int Quantity);

// نتيجة التوزيع: الحالة، والتوزيع نفسه، والكمية اللي ملقيتش تعهد يغطيها
public record PledgeAllocationResult(
    PledgeAllocationStatus Status,
    IReadOnlyList<PledgeAllocationItem> Allocations,
    int Remaining);

// توزيع كمية مسلّمة على تعهدات بند واحد: من الأقدم للأحدث، وكل تعهد بياخد
// اللي يكفي منه، والباقي بيفضل على التعهدات اللي بعده زي ما هو.
// دالة نقية (مفيش حفظ ولا تعديل على التعهدات) عشان القاعدة تتختبر لوحدها.
public static class PledgeAllocation
{
    public static PledgeAllocationResult Allocate(IEnumerable<InKindDonation>? pledges, int quantity)
    {
        // المقبولة بس: التعهد المعلّق ما بيتحجزش ولا بيُسلَّم ولا بيُقبل
        // ضمنيًا أبدًا — القبول قرار حكيم صريح قبل أي تسليم، حتى لو المعلّق
        // أقدم من المقبول. المسلّمة والمرفوضة والملغية مش داخلة كمان.
        var active = (pledges ?? Enumerable.Empty<InKindDonation>())
            .Where(p => p.Status == DonationStatus.Verified)
            .OrderBy(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .ToList();

        if (active.Count == 0)
            return new PledgeAllocationResult(PledgeAllocationStatus.NoActivePledges, [], 0);

        var allocations = new List<PledgeAllocationItem>();
        var remaining = quantity;

        foreach (var pledge in active)
        {
            if (remaining == 0) break;

            var take = Math.Min(remaining, pledge.Quantity);
            if (take <= 0) continue;

            allocations.Add(new PledgeAllocationItem(pledge, take));
            remaining -= take;
        }

        if (remaining > 0)
            return new PledgeAllocationResult(PledgeAllocationStatus.InsufficientQuantity, allocations, remaining);

        return new PledgeAllocationResult(PledgeAllocationStatus.Allocated, allocations, 0);
    }
}
