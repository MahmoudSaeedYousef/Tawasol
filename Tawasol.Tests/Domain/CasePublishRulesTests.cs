using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// إيقاف النشر: الحالة بتفضل Published، والعمود IsPublished بس هو اللي بيخليها تختفي.
public class CasePublishRulesTests
{
    private static Case NewPublishedCase()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Fact]
    public void Pausing_keeps_the_status_published_and_turns_the_flag_off()
    {
        var @case = NewPublishedCase();

        @case.SetPublishState(false);

        Assert.False(@case.IsPublished);
        Assert.Equal(CaseStatus.Published, @case.Status);
    }

    [Fact]
    public void Publishing_again_turns_the_flag_back_on()
    {
        var @case = NewPublishedCase();
        @case.SetPublishState(false);

        @case.SetPublishState(true);

        Assert.True(@case.IsPublished);
    }

    [Fact]
    public void Publishing_a_pending_case_without_any_research_is_allowed()
    {
        // البحث الميداني اختياري: الحكيم ينشر على طول لو الحالة مش محتاجة بحث
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

        @case.TransitionTo(CaseStatus.Published);

        Assert.Equal(CaseStatus.Published, @case.Status);
        Assert.NotNull(@case.ApprovedAt);
    }

    [Fact]
    public void Publishing_after_a_research_request_but_before_it_is_done_is_allowed()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.NeedsResearch);

        @case.TransitionTo(CaseStatus.Published);

        Assert.Equal(CaseStatus.Published, @case.Status);
    }

    [Fact]
    public void Publishing_a_case_whose_research_was_impossible_is_allowed()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.NeedsResearch);
        @case.TransitionTo(CaseStatus.UnableToResearch);

        @case.TransitionTo(CaseStatus.Published);

        Assert.Equal(CaseStatus.Published, @case.Status);
    }

    [Fact]
    public void A_rejected_case_is_not_published()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Rejected, rejectionReason: "مش من سكان القرية");

        Assert.Throws<DomainException>(() => @case.TransitionTo(CaseStatus.Published));
        Assert.Equal(CaseStatus.Rejected, @case.Status);
    }

    [Fact]
    public void A_fulfilled_case_is_not_published_again()
    {
        var @case = NewPublishedCase();
        @case.AddContribution(100m);
        Assert.Equal(CaseStatus.Fulfilled, @case.Status);

        Assert.Throws<DomainException>(() => @case.TransitionTo(CaseStatus.Published));
        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
    }

    [Fact]
    public void An_already_published_case_is_not_published_again()
    {
        // مفيش نشر مكرر: مفيش ApprovedAt جديد ولا حدث نشر تاني
        var @case = NewPublishedCase();
        var approvedAt = @case.ApprovedAt;

        Assert.Throws<DomainException>(() => @case.TransitionTo(CaseStatus.Published));
        Assert.Equal(CaseStatus.Published, @case.Status);
        Assert.Equal(approvedAt, @case.ApprovedAt);
    }

    [Fact]
    public void Publishing_after_the_research_stage_is_allowed()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);

        Assert.Equal(CaseStatus.Published, @case.Status);
    }

    [Fact]
    public void A_case_that_was_never_published_cannot_be_paused()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

        Assert.Throws<DomainException>(() => @case.SetPublishState(false));
    }
}
