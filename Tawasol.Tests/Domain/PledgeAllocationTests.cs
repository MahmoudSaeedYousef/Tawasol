using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Domain;

// توزيع الكمية المسلّمة على تعهدات البند: الأقدم الأول، وكل تعهد بياخد اللي
// يكفي منه، والباقي بيفضل على التعهدات اللي بعده.
public class PledgeAllocationTests
{
    private static InKindDonation Pledge(int quantity, DateTime createdAt, DonationStatus status = DonationStatus.Verified)
    {
        var pledge = new InKindDonation(Guid.NewGuid(), Guid.NewGuid(), ItemCondition.New, quantity)
        {
            Status = status
        };

        // CreatedAt بيتظبط من الدومين، وبنغيّره هنا عشان الترتيب يبقى محدد في الاختبار
        // (الـ setter خاص، فبنوصله بالريفلكشن)
        typeof(InKindDonation)
            .GetProperty(nameof(InKindDonation.CreatedAt))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(pledge, [createdAt]);

        return pledge;
    }

    [Fact]
    public void Allocates_from_the_oldest_pledge_first()
    {
        var older = Pledge(2, new DateTime(2026, 1, 1));
        var newer = Pledge(5, new DateTime(2026, 2, 1));

        var result = PledgeAllocation.Allocate(new[] { newer, older }, 2);

        Assert.Equal(PledgeAllocationStatus.Allocated, result.Status);
        Assert.Single(result.Allocations);
        Assert.Same(older, result.Allocations[0].Pledge);
        Assert.Equal(2, result.Allocations[0].Quantity);
    }

    [Fact]
    public void Splits_the_delivered_quantity_across_pledges()
    {
        var older = Pledge(2, new DateTime(2026, 1, 1));
        var newer = Pledge(5, new DateTime(2026, 2, 1));

        var result = PledgeAllocation.Allocate(new[] { older, newer }, 4);

        Assert.Equal(PledgeAllocationStatus.Allocated, result.Status);
        Assert.Equal(2, result.Allocations.Count);
        Assert.Equal(2, result.Allocations[0].Quantity);
        Assert.Equal(2, result.Allocations[1].Quantity);
        Assert.Equal(4, result.Allocations.Sum(a => a.Quantity));
        Assert.Equal(0, result.Remaining);
    }

    [Fact]
    public void Reports_insufficient_quantity_when_pledges_do_not_cover_the_delivery()
    {
        var only = Pledge(2, new DateTime(2026, 1, 1));

        var result = PledgeAllocation.Allocate(new[] { only }, 5);

        Assert.Equal(PledgeAllocationStatus.InsufficientQuantity, result.Status);
        Assert.Equal(2, result.Allocations.Single().Quantity);
        Assert.Equal(3, result.Remaining);
    }

    [Fact]
    public void Reports_no_active_pledges_when_every_pledge_is_finished()
    {
        var delivered = Pledge(2, new DateTime(2026, 1, 1), DonationStatus.Delivered);
        var rejected = Pledge(2, new DateTime(2026, 1, 2), DonationStatus.Rejected);
        var cancelled = Pledge(2, new DateTime(2026, 1, 3), DonationStatus.Cancelled);

        var result = PledgeAllocation.Allocate(new[] { delivered, rejected, cancelled }, 1);

        Assert.Equal(PledgeAllocationStatus.NoActivePledges, result.Status);
        Assert.Empty(result.Allocations);
    }

    [Fact]
    public void Pending_pledges_are_allocated_like_verified_ones()
    {
        var pending = Pledge(3, new DateTime(2026, 1, 1), DonationStatus.Pending);

        var result = PledgeAllocation.Allocate(new[] { pending }, 3);

        Assert.Equal(PledgeAllocationStatus.Allocated, result.Status);
        Assert.Same(pending, result.Allocations.Single().Pledge);
        Assert.Equal(3, result.Allocations.Single().Quantity);
    }

    [Fact]
    public void No_delivery_quantity_means_nothing_to_allocate()
    {
        var pledge = Pledge(3, new DateTime(2026, 1, 1));

        var result = PledgeAllocation.Allocate(new[] { pledge }, 0);

        Assert.Equal(PledgeAllocationStatus.Allocated, result.Status);
        Assert.Empty(result.Allocations);
        Assert.Equal(0, result.Remaining);
    }
}
