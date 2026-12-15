using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// المتعهد بيه والفلوس المستلمة حاجتين منفصلتين على الحالة:
// التعهد بيسجل فلوس متوقعة، والتأكيد هو اللي بيحولها لمستلمة.
public class CasePledgeAccountingTests
{
    private static Case PublishedCase(decimal target = 1000m)
    {
        var @case = new Case("حالة", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Fact]
    public void A_pledge_raises_the_pledged_amount_and_leaves_the_collected_alone()
    {
        var @case = PublishedCase();

        @case.AddPledge(400m);

        Assert.Equal(400m, @case.PledgedAmount);
        Assert.Equal(0m, @case.CollectedAmount);
        Assert.Equal(600m, @case.RemainingToPledge);
    }

    [Fact]
    public void A_pledge_bigger_than_the_remaining_is_refused()
    {
        var @case = PublishedCase();
        @case.AddPledge(900m);

        Assert.Throws<DomainException>(() => @case.AddPledge(200m));
        Assert.Equal(900m, @case.PledgedAmount);
    }

    [Fact]
    public void A_pledge_on_a_case_that_is_not_published_is_refused()
    {
        var @case = new Case("حالة", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid());

        Assert.Throws<DomainException>(() => @case.AddPledge(100m));
    }

    [Fact]
    public void The_case_waits_for_confirmation_once_pledges_cover_the_target()
    {
        var @case = PublishedCase();

        @case.AddPledge(700m);
        Assert.False(@case.IsAwaitingConfirmation);

        @case.AddPledge(300m);
        Assert.True(@case.IsAwaitingConfirmation);
        Assert.Equal(0m, @case.CollectedAmount);
    }

    [Fact]
    public void Releasing_a_pledge_returns_it_to_the_remaining_and_opens_the_case_again()
    {
        var @case = PublishedCase();
        @case.AddPledge(1000m);

        @case.ReleasePledge(300m);

        Assert.Equal(700m, @case.PledgedAmount);
        Assert.Equal(300m, @case.RemainingToPledge);
        Assert.False(@case.IsAwaitingConfirmation);
    }

    [Fact]
    public void Releasing_more_than_was_pledged_is_refused()
    {
        var @case = PublishedCase();
        @case.AddPledge(200m);

        Assert.Throws<DomainException>(() => @case.ReleasePledge(300m));
    }

    [Fact]
    public void Confirming_a_pledge_moves_it_from_pledged_to_collected()
    {
        var @case = PublishedCase();
        @case.AddPledge(400m);

        @case.ConfirmPledge(400m);

        Assert.Equal(0m, @case.PledgedAmount);
        Assert.Equal(400m, @case.CollectedAmount);
        Assert.Equal(CaseStatus.Published, @case.Status);
    }

    [Fact]
    public void After_a_partial_confirmation_the_remaining_subtracts_the_collected()
    {
        // سيناريو محمود بالحرف: هدف 2000، تعهد 1000، الحكيم يقبل،
        // المتبقي لازم يبقى 1000 ومحاولة تعهد 2000 تترفض.
        var @case = PublishedCase(target: 2000m);
        @case.AddPledge(1000m);
        Assert.Equal(1000m, @case.RemainingToPledge);

        @case.ConfirmPledge(1000m);

        Assert.Equal(1000m, @case.CollectedAmount);
        Assert.Equal(0m, @case.PledgedAmount);
        Assert.Equal(1000m, @case.RemainingToPledge);
        Assert.Throws<DomainException>(() => @case.AddPledge(2000m));

        // ورفض تعهد جديد بيرجّع مبلغه للمتبقي
        @case.AddPledge(1000m);
        Assert.Equal(0m, @case.RemainingToPledge);
        Assert.True(@case.IsAwaitingConfirmation);
        @case.ReleasePledge(1000m);
        Assert.Equal(1000m, @case.RemainingToPledge);
        Assert.False(@case.IsAwaitingConfirmation);
    }

    [Fact]
    public void Confirming_the_pledges_that_cover_the_target_fulfils_the_case()
    {
        var @case = PublishedCase();
        @case.AddPledge(600m);
        @case.AddPledge(400m);

        @case.ConfirmPledge(600m);
        Assert.Equal(CaseStatus.Published, @case.Status);

        @case.ConfirmPledge(400m);
        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
        Assert.Equal(1000m, @case.CollectedAmount);
    }
}
