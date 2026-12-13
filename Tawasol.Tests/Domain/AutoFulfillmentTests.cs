using Tawasol.Application.Common.Security;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Domain;

// الإكمال التلقائي: الحالة بتتكمل لوحدها لما المؤكد المستلم يوصل الهدف
// (فلوس)، أو لما كل بنودها تتسلم (عناصر). المتعهد بيه اللي لسه Pending
// مش بيتحسب، ومفيش أي إكمال من التطبيق.
public class AutoFulfillmentTests
{
    private static Case PublishedMoneyCase(decimal target = 100m)
    {
        var @case = new Case("حالة مالية", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static Case PublishedItemCase(int itemTarget)
    {
        var @case = new Case("حالة عينية", "وصف", null, 0m, CaseItemType.PhysicalItem, Guid.NewGuid());
        @case.AddItem("دوا", "وصف", CaseItemType.PhysicalItem, itemTarget);
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Fact]
    public void A_partial_collection_does_not_complete_the_case()
    {
        var @case = PublishedMoneyCase();

        @case.AddContribution(60m);

        Assert.Equal(CaseStatus.Published, @case.Status);
        Assert.Null(@case.FulfilledAt);
    }

    [Fact]
    public void Reaching_the_target_exactly_completes_the_case()
    {
        var @case = PublishedMoneyCase();

        @case.AddContribution(60m);
        @case.AddContribution(40m);

        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
        Assert.NotNull(@case.FulfilledAt);
        Assert.Equal(100m, @case.CollectedAmount);
    }

    [Fact]
    public void A_pending_pledge_does_not_complete_the_case_until_it_is_confirmed()
    {
        var @case = PublishedMoneyCase();

        // الهدف اتغطى بالتعهدات بس، والمبلغ لسه ما وصلش: الحالة مستنية تأكيد
        @case.AddPledge(100m);

        Assert.Equal(CaseStatus.Published, @case.Status);
        Assert.True(@case.IsAwaitingConfirmation);
        Assert.Equal(0m, @case.CollectedAmount);

        @case.ConfirmPledge(100m);

        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
        Assert.Equal(100m, @case.CollectedAmount);
    }

    [Fact]
    public void A_case_completes_when_every_item_is_delivered()
    {
        var @case = PublishedItemCase(itemTarget: 3);
        var item = @case.Items.Single();

        item.Pledge(3);
        item.Fulfill(1);

        // لسه فيه بند مش مستلم بالكامل
        Assert.Equal(CaseItemStatus.Pledged, item.Status);
        Assert.Equal(CaseStatus.Published, @case.Status);

        item.Fulfill(2);

        Assert.Equal(CaseItemStatus.Delivered, item.Status);
        Assert.True(@case.AllItemsDelivered);

        @case.TransitionTo(CaseStatus.Fulfilled);

        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
        Assert.NotNull(@case.FulfilledAt);
    }

    [Fact]
    public void A_donation_confirmed_after_completion_is_recorded_and_the_case_stays_fulfilled()
    {
        var @case = PublishedMoneyCase();
        @case.AddContribution(100m);
        var fulfilledAt = @case.FulfilledAt;

        // فلوس وصلت بعد ما الحالة اتكملت: بتتسجل في المستلم ومبتضيعش
        @case.AddContribution(50m);

        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
        Assert.Equal(150m, @case.CollectedAmount);
        Assert.Equal(fulfilledAt, @case.FulfilledAt);
    }

    [Fact]
    public void A_pledge_confirmed_after_completion_is_recorded_too()
    {
        var @case = PublishedMoneyCase();
        @case.AddContribution(100m);

        @case.ConfirmPledge(30m);

        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
        Assert.Equal(130m, @case.CollectedAmount);
    }

    [Fact]
    public void A_case_that_is_not_published_or_fulfilled_still_rejects_contributions()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

        // لسه Pending: مفيش تحصيل قبل النشر
        Assert.Throws<Tawasol.Domain.Exceptions.DomainException>(() => @case.AddContribution(10m));
    }

    [Fact]
    public void The_hakim_cannot_complete_a_case_from_the_status_endpoint()
    {
        // الإكمال بيحصل وقت تأكيد التبرع أو الاستلام بس
        Assert.False(CaseAccess.CanChangeStatus(CaseAccess.HakimRole, CaseStatus.Published, CaseStatus.Fulfilled));

        // وباقي الانتقالات اللي الموبايل بيستخدمها شغالة زي ما هي
        Assert.True(CaseAccess.CanChangeStatus(CaseAccess.HakimRole, CaseStatus.Published, CaseStatus.Rejected));
        Assert.True(CaseAccess.CanChangeStatus(CaseAccess.HakimRole, CaseStatus.NeedsResearch, CaseStatus.UnableToResearch));
        Assert.True(CaseAccess.CanChangeStatus(CaseAccess.ResearcherRole, CaseStatus.NeedsResearch, CaseStatus.UnableToResearch));
        Assert.False(CaseAccess.CanChangeStatus(CaseAccess.ResearcherRole, CaseStatus.NeedsResearch, CaseStatus.Published));
    }
}
