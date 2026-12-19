using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tawasol.Application.BackgroundJobs;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// جوب التذكيرات: مفيش رفض تلقائي أبدًا، والطلب القديم اللي عدت
// مهلته بيفضل Pending والمبلغ محجوز لحد قرار الحكيم.
public class DonationExpiryJobTests
{
    private static Case PublishedCase(decimal target = 1000m)
    {
        var @case = new Case("حالة", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static Donation Pledge(Case @case, decimal amount, int hoursAgo)
    {
        var donation = Donation.CreateFinancial(Guid.NewGuid(), amount, proofPictureUrl: null, caseId: @case.Id);
        donation.StartConfirmationWindow(DateTime.UtcNow.AddHours(-hoursAgo));
        return donation;
    }

    private static DonationConfirmationExpiryJob Build(Donation donation, Case @case)
    {
        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByStatusAsync(DonationStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Donation> { donation });
        donations.Setup(r => r.GetByIdForUpdateAsync(donation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation);
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation.Amount ?? 0);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        return new DonationConfirmationExpiryJob(
            donations.Object,
            cases.Object,
            Mock.Of<IUserRepository>(),
            Mock.Of<INotificationRepository>(),
            Mock.Of<ISmartNotificationService>(),
            Mock.Of<ICaseUpdateService>(),
            Mock.Of<IUnitOfWork>(),
            NullLogger<DonationConfirmationExpiryJob>.Instance);
    }

    [Fact]
    public async Task An_old_request_past_its_deadline_is_never_auto_rejected()
    {
        var @case = PublishedCase();
        @case.AddPledge(400m);
        var donation = Pledge(@case, 400m, hoursAgo: 73);
        donation.MarkReminderSent(isFinal: true);

        await Build(donation, @case).Invoke();

        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.Equal(400m, @case.PledgedAmount);
        Assert.Null(donation.RejectionReason);
        Assert.NotNull(donation.HakimReminderSentAt);
    }

    [Fact]
    public async Task A_pledge_that_is_still_within_its_window_is_left_alone()
    {
        var @case = PublishedCase();
        @case.AddPledge(400m);
        var donation = Pledge(@case, 400m, hoursAgo: 10);

        await Build(donation, @case).Invoke();

        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.Equal(400m, @case.PledgedAmount);
    }
}
