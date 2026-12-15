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

// جوب المهلة: التعهد اللي عدّت الـ٧٢ ساعة بيتحرر والمبلغ يرجع للمتبقي،
// واللي لسه في وقته بيتسيب.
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
    public async Task An_expired_pledge_is_released_and_the_case_gets_its_amount_back()
    {
        var @case = PublishedCase();
        @case.AddPledge(400m);
        var donation = Pledge(@case, 400m, hoursAgo: 73);
        donation.MarkReminderSent(isFinal: true);

        await Build(donation, @case).Invoke();

        Assert.Equal(DonationStatus.Rejected, donation.Status);
        Assert.Equal(0m, @case.PledgedAmount);
        Assert.Equal("انتهت مهلة تأكيد التحويل.", donation.RejectionReason);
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
