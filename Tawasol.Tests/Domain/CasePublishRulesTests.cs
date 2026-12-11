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
    public void Publishing_a_case_that_was_never_researched_is_refused()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

        Assert.Throws<DomainException>(() => @case.TransitionTo(CaseStatus.Published));
        Assert.Equal(CaseStatus.Pending, @case.Status);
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
