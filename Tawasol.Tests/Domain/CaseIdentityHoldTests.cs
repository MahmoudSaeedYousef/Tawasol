using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Domain;

// الحالة اللي صاحبها هويته لسه ما اتأكدتش: بتتحفظ وتتعامل عادي، لكن عليها
// علامة بتخليها مخفية لحد ما الحكيم يوافق على الهوية.
public class CaseIdentityHoldTests
{
    private static Case NewCase(Guid createdBy) =>
        new("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, createdBy);

    [Fact]
    public void A_new_case_is_not_held_for_identity_by_default()
    {
        var @case = NewCase(Guid.NewGuid());

        Assert.False(@case.IsAwaitingIdentity);
    }

    [Fact]
    public void Holding_and_releasing_the_identity_flag_moves_the_case_between_states()
    {
        var @case = NewCase(Guid.NewGuid());

        @case.HoldForIdentity();
        Assert.True(@case.IsAwaitingIdentity);

        @case.ReleaseIdentityHold();
        Assert.False(@case.IsAwaitingIdentity);
    }

    [Fact]
    public void Releasing_the_flag_does_not_touch_the_case_status_or_publishing()
    {
        var @case = NewCase(Guid.NewGuid());
        @case.HoldForIdentity();

        @case.ReleaseIdentityHold();

        // الحالة بتفضل في مرحلتها، والنشر بيتحكم فيه بقواعد النشر العادية
        Assert.Equal(CaseStatus.Pending, @case.Status);
        Assert.True(@case.IsPublished);
    }
}
