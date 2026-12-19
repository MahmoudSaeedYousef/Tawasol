using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// مهلة قديمة لطلبات من غير إيصال + تمديد الحكيم الثابت ورفض بسبب
public class DonationConfirmationWindowTests
{
    private static Donation Pledge() =>
        Donation.CreateFinancial(Guid.NewGuid(), 500m, proofPictureUrl: null, caseId: Guid.NewGuid());

    [Fact]
    public void The_window_is_seventy_two_hours_from_the_start()
    {
        var donation = Pledge();
        var start = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

        donation.StartConfirmationWindow(start);

        Assert.Equal(start.AddHours(72), donation.ConfirmDeadline);
    }

    [Fact]
    public void The_hours_left_round_up_and_stop_at_zero()
    {
        var donation = Pledge();
        var start = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        donation.StartConfirmationWindow(start);

        Assert.Equal(72, donation.HoursLeftToConfirm(start));
        Assert.Equal(1, donation.HoursLeftToConfirm(start.AddHours(71).AddMinutes(10)));
        Assert.Equal(0, donation.HoursLeftToConfirm(start.AddHours(80)));
    }

    [Fact]
    public void A_pledge_is_expired_only_after_its_deadline()
    {
        var donation = Pledge();
        var start = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        donation.StartConfirmationWindow(start);

        Assert.False(donation.IsExpired(start.AddHours(71)));
        Assert.True(donation.IsExpired(start.AddHours(72)));
    }

    [Fact]
    public void A_donation_without_a_window_never_expires()
    {
        var donation = Pledge();

        Assert.False(donation.IsExpired(DateTime.UtcNow.AddYears(1)));
        Assert.Equal(0, donation.HoursLeftToConfirm(DateTime.UtcNow.AddYears(1)));
    }

    [Fact]
    public void The_reminders_are_marked_once_each()
    {
        var donation = Pledge();

        donation.MarkReminderSent(isFinal: false);
        Assert.NotNull(donation.ReminderSentAt);
        Assert.Null(donation.FinalReminderSentAt);

        donation.MarkReminderSent(isFinal: true);
        Assert.NotNull(donation.FinalReminderSentAt);
    }

    [Fact]
    public void The_extension_is_fixed_seventy_two_hours_from_the_extension_moment()
    {
        var donation = Pledge();
        var start = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        donation.StartConfirmationWindow(start);
        donation.MarkReminderSent(isFinal: false);
        donation.MarkReminderSent(isFinal: true);

        var extendedAt = start.AddHours(80);
        donation.Extend(extendedAt);

        Assert.Equal(extendedAt.AddHours(72), donation.ConfirmDeadline);
        Assert.Equal(extendedAt, donation.ExtendedAt);
        Assert.Null(donation.ReminderSentAt);
        Assert.Null(donation.FinalReminderSentAt);

        // يقدر الحكيم يمدد تاني، وكل مرة +72 من لحظتها
        donation.Extend(extendedAt.AddHours(10));
        Assert.Equal(extendedAt.AddHours(82), donation.ConfirmDeadline);
    }

    [Fact]
    public void An_accepted_donation_cannot_be_extended()
    {
        var donation = Pledge();
        donation.StartConfirmationWindow();
        donation.Verify();

        Assert.Throws<DomainException>(() => donation.Extend());
    }

    [Fact]
    public void Rejecting_keeps_the_reason_without_extra_spaces()
    {
        var donation = Pledge();

        donation.Reject("  التحويل مش واضح في الإيصال  ");

        Assert.Equal(DonationStatus.Rejected, donation.Status);
        Assert.Equal("التحويل مش واضح في الإيصال", donation.RejectionReason);
    }

    [Fact]
    public void Rejecting_without_a_written_reason_is_refused()
    {
        var donation = Pledge();

        Assert.Throws<DomainException>(() => donation.Reject());
        Assert.Throws<DomainException>(() => donation.Reject("   "));
        Assert.Equal(DonationStatus.Pending, donation.Status);
    }
}
