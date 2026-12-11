using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// سبب رفض التعهد: بيتخزن لو الحكيم كتبه، وبيتبعت للمتعهد في تعهداته.
public class InKindDonationRejectionTests
{
    private static InKindDonation Pledge() =>
        new(Guid.NewGuid(), Guid.NewGuid(), ItemCondition.New, 2);

    [Fact]
    public void The_reason_is_empty_until_the_pledge_is_rejected()
    {
        var pledge = Pledge();

        Assert.Null(pledge.RejectionReason);
    }

    [Fact]
    public void Rejecting_with_a_reason_keeps_it_without_extra_spaces()
    {
        var pledge = Pledge();

        pledge.Reject("  الكمية مش مطابقة للوصف  ");

        Assert.Equal(DonationStatus.Rejected, pledge.Status);
        Assert.Equal("الكمية مش مطابقة للوصف", pledge.RejectionReason);
    }

    [Fact]
    public void Rejecting_without_a_reason_leaves_it_empty()
    {
        var pledge = Pledge();

        pledge.Reject();

        Assert.Equal(DonationStatus.Rejected, pledge.Status);
        Assert.Null(pledge.RejectionReason);
    }

    [Fact]
    public void Rejecting_with_a_blank_reason_leaves_it_empty()
    {
        var pledge = Pledge();

        pledge.Reject("   ");

        Assert.Null(pledge.RejectionReason);
    }

    [Fact]
    public void Rejecting_a_pledge_that_is_not_pending_is_refused()
    {
        var pledge = Pledge();
        pledge.Verify();

        Assert.Throws<DomainException>(() => pledge.Reject("سبب"));
        Assert.Null(pledge.RejectionReason);
    }
}
