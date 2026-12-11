using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Domain;

// سبب الرفض اللي بيتعرض للمتعهد في «تعهداتي»: للمرفوض بس
public class InKindDonationRejectionViewTests
{
    private static InKindDonation Pledge() =>
        new(Guid.NewGuid(), Guid.NewGuid(), ItemCondition.New, 1);

    [Fact]
    public void A_rejected_pledge_shows_the_reason_the_hakim_wrote()
    {
        var pledge = Pledge();
        pledge.Reject("الكمية مش مطابقة");

        Assert.Equal("الكمية مش مطابقة", pledge.RejectionReasonForDonor);
    }

    [Fact]
    public void A_rejected_pledge_without_a_reason_shows_nothing()
    {
        var pledge = Pledge();
        pledge.Reject();

        Assert.Null(pledge.RejectionReasonForDonor);
    }

    [Fact]
    public void A_pending_pledge_shows_no_reason()
    {
        var pledge = Pledge();

        Assert.Null(pledge.RejectionReasonForDonor);
    }

    [Fact]
    public void An_accepted_pledge_shows_no_reason()
    {
        var pledge = Pledge();
        pledge.Verify();

        Assert.Null(pledge.RejectionReasonForDonor);
    }
}
