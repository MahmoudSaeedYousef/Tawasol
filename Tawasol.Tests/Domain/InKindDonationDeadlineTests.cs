using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Domain;

// ميعاد تأكيد التعهد: 48 ساعة من إنشاء التعهد، وهو نفس الرقم اللي
// PledgeExpirationJob بيلغي بيه التعهدات المعلقة.
public class InKindDonationDeadlineTests
{
    private static InKindDonation Pledge() =>
        new(Guid.NewGuid(), Guid.NewGuid(), ItemCondition.New, 3);

    [Fact]
    public void The_deadline_is_forty_eight_hours_after_creation()
    {
        var pledge = Pledge();

        Assert.Equal(pledge.CreatedAt.AddHours(48), pledge.ConfirmationDeadline);
    }

    [Fact]
    public void A_fresh_pledge_has_the_full_forty_eight_hours_left()
    {
        var pledge = Pledge();

        Assert.Equal(48, pledge.HoursLeftToConfirm(pledge.CreatedAt));
    }

    [Fact]
    public void The_hours_left_round_up_to_the_next_hour()
    {
        var pledge = Pledge();

        Assert.Equal(1, pledge.HoursLeftToConfirm(pledge.CreatedAt.AddHours(47).AddMinutes(5)));
    }

    [Fact]
    public void The_hours_left_stop_at_zero_after_the_deadline()
    {
        var pledge = Pledge();

        Assert.Equal(0, pledge.HoursLeftToConfirm(pledge.CreatedAt.AddHours(60)));
    }

    [Fact]
    public void A_pending_pledge_shows_its_deadline_and_hours_left()
    {
        var pledge = Pledge();

        Assert.Equal(pledge.ConfirmationDeadline, pledge.PendingConfirmationDeadline);
        Assert.Equal(48, pledge.PendingHoursLeftToConfirm(pledge.CreatedAt));
    }

    [Fact]
    public void A_pledge_that_is_no_longer_pending_shows_neither()
    {
        var pledge = Pledge();
        pledge.Verify();

        Assert.Null(pledge.PendingConfirmationDeadline);
        Assert.Null(pledge.PendingHoursLeftToConfirm(pledge.CreatedAt));
    }
}
