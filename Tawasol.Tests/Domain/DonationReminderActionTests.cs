using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Domain;

// قرار الجوب لكل تعهد: تذكير أول بعد ٤٨ ساعة، تذكير أخير في آخر ٦ ساعات،
// وتحرير لما المهلة تخلص. كل واحد مرة واحدة بس.
public class DonationReminderActionTests
{
    private static readonly DateTime Start = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    private static Donation Pledge()
    {
        var donation = Donation.CreateFinancial(Guid.NewGuid(), 500m, proofPictureUrl: null, caseId: Guid.NewGuid());
        donation.StartConfirmationWindow(Start);
        return donation;
    }

    [Fact]
    public void Nothing_happens_in_the_first_two_days()
    {
        var donation = Pledge();

        Assert.Equal(DonationReminderAction.None, donation.NextReminderAction(Start.AddHours(10)));
    }

    [Fact]
    public void The_first_reminder_comes_after_forty_eight_hours()
    {
        var donation = Pledge();

        Assert.Equal(DonationReminderAction.FirstReminder, donation.NextReminderAction(Start.AddHours(48)));
    }

    [Fact]
    public void The_first_reminder_is_not_repeated()
    {
        var donation = Pledge();
        donation.MarkReminderSent(isFinal: false);

        Assert.Equal(DonationReminderAction.None, donation.NextReminderAction(Start.AddHours(50)));
    }

    [Fact]
    public void The_final_reminder_comes_in_the_last_six_hours()
    {
        var donation = Pledge();
        donation.MarkReminderSent(isFinal: false);

        Assert.Equal(DonationReminderAction.FinalReminder, donation.NextReminderAction(Start.AddHours(67)));
    }

    [Fact]
    public void The_final_reminder_is_not_repeated()
    {
        var donation = Pledge();
        donation.MarkReminderSent(isFinal: false);
        donation.MarkReminderSent(isFinal: true);

        Assert.Equal(DonationReminderAction.None, donation.NextReminderAction(Start.AddHours(68)));
    }

    [Fact]
    public void The_pledge_expires_when_the_deadline_passes()
    {
        var donation = Pledge();
        donation.MarkReminderSent(isFinal: true);

        Assert.Equal(DonationReminderAction.Expire, donation.NextReminderAction(Start.AddHours(72)));
    }

    [Fact]
    public void A_confirmed_pledge_needs_nothing()
    {
        var donation = Pledge();
        donation.Verify();

        Assert.Equal(DonationReminderAction.None, donation.NextReminderAction(Start.AddHours(80)));
    }

    [Fact]
    public void A_donation_without_a_deadline_needs_nothing()
    {
        var donation = Donation.CreateFinancial(Guid.NewGuid(), 100m, proofPictureUrl: null, caseId: Guid.NewGuid());

        Assert.Equal(DonationReminderAction.None, donation.NextReminderAction(Start.AddYears(1)));
    }
}
