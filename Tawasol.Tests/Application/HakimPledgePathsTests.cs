using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Donations.Commands.ExtendDonationDeadline;
using Tawasol.Application.Features.Donations.Commands.RejectDonation;
using Tawasol.Application.Features.Donations.Commands.VerifyDonation;
using Tawasol.Application.Features.Donations.Queries.GetPendingDonations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// مسارات الحكيم على التعهد: تأكيد، رفض بتحرير، تمديد، ومنع إقفال الحالة
public class HakimPledgePathsTests
{
    private static Case PublishedCase(decimal target = 1000m)
    {
        var @case = new Case("حالة", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static Donation Pledge(Case @case, decimal amount)
    {
        var donation = Donation.CreateFinancial(Guid.NewGuid(), amount, proofPictureUrl: null, caseId: @case.Id);
        donation.StartConfirmationWindow();
        return donation;
    }

    private static VerifyDonationCommandHandler VerifyHandler(Donation donation, Case @case, Mock<ICaseUpdateService> events)
    {
        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByIdForUpdateAsync(donation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(donation);
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation.Amount ?? 0);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var wallets = new Mock<IWalletRepository>();
        wallets.Setup(r => r.GetByCategoryForUpdateAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Wallet(WalletCategory.CasesFund));

        return new VerifyDonationCommandHandler(
            donations.Object,
            Mock.Of<ITransactionRepository>(),
            cases.Object,
            wallets.Object,
            Mock.Of<IUserRepository>(),
            Mock.Of<INotificationRepository>(),
            Mock.Of<ISmartNotificationService>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<IPointsService>(),
            events.Object);
    }

    [Fact]
    public async Task Confirming_a_pledge_moves_it_from_pledged_to_collected()
    {
        var @case = PublishedCase();
        @case.AddPledge(400m);
        var donation = Pledge(@case, 400m);
        var events = new Mock<ICaseUpdateService>();

        var result = await VerifyHandler(donation, @case, events).Handle(
            new VerifyDonationCommand(donation.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0m, @case.PledgedAmount);
        Assert.Equal(400m, @case.CollectedAmount);
    }

    [Fact]
    public async Task Confirming_a_legacy_donation_that_was_not_counted_as_pledged_still_adds_to_collected()
    {
        var @case = PublishedCase();
        var donation = Pledge(@case, 300m); // مفيش AddPledge: تبرع قديم
        var events = new Mock<ICaseUpdateService>();

        var result = await VerifyHandler(donation, @case, events).Handle(
            new VerifyDonationCommand(donation.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0m, @case.PledgedAmount);
        Assert.Equal(300m, @case.CollectedAmount);
    }

    [Fact]
    public async Task Verifying_a_legacy_donation_that_would_pass_the_target_is_refused()
    {
        // تعهد قديم 2000 على هدف 2000 والمحصّل أصلاً 1000: الاعتماد يترفض
        // والمبلغ يفضل معلّق، بدل ما المحصّل يعدّي الهدف بصمت.
        var @case = PublishedCase(target: 2000m);
        @case.CollectedAmount = 1000m;
        var donation = Pledge(@case, 2000m);
        var events = new Mock<ICaseUpdateService>();

        var result = await VerifyHandler(donation, @case, events).Handle(
            new VerifyDonationCommand(donation.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("المبلغ أكبر من المتبقي على الحالة", result.Errors!.Single());
        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.Equal(1000m, @case.CollectedAmount);
    }

    [Fact]
    public async Task Rejecting_a_pledge_returns_the_amount_and_keeps_the_reason()
    {
        var @case = PublishedCase();
        @case.AddPledge(500m);
        var donation = Pledge(@case, 500m);

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByIdForUpdateAsync(donation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(donation);
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(500m);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var events = new Mock<ICaseUpdateService>();
        var handler = new RejectDonationCommandHandler(donations.Object, cases.Object,
            Mock.Of<IUserRepository>(), Mock.Of<INotificationRepository>(),
            Mock.Of<ISmartNotificationService>(), Mock.Of<IUnitOfWork>(), events.Object);

        var result = await handler.Handle(new RejectDonationCommand(donation.Id, "التحويل مش واضح"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0m, @case.PledgedAmount);
        Assert.Equal(1000m, @case.RemainingToPledge); // الهدف كله بقى متاح تاني
        Assert.Equal("التحويل مش واضح", donation.RejectionReason);
        events.Verify(e => e.NotifyDonationRejectedAsync(
            @case.Id, donation.Id, "التحويل مش واضح", donation.DonorId, 500m), Times.Once);
    }

    [Fact]
    public async Task Extending_is_fixed_seventy_two_hours_from_now_and_can_repeat()
    {
        var @case = PublishedCase();
        var donation = Pledge(@case, 200m);
        var before = DateTime.UtcNow;

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByIdForUpdateAsync(donation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(donation);

        var handler = new ExtendDonationDeadlineCommandHandler(
            donations.Object, Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>());

        var first = await handler.Handle(new ExtendDonationDeadlineCommand(donation.Id), CancellationToken.None);
        var second = await handler.Handle(new ExtendDonationDeadlineCommand(donation.Id), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.InRange(first.Data, before.AddHours(72), DateTime.UtcNow.AddHours(72));
        Assert.True(second.IsSuccess);
        Assert.True(second.Data >= first.Data);
    }

    [Fact]
    public async Task The_review_queue_shows_the_deadline_and_hours_left()
    {
        var @case = PublishedCase();
        var donation = Pledge(@case, 250m);

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByStatusAsync(DonationStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Donation> { donation });

        var handler = new GetPendingDonationsQueryHandler(
            donations.Object, Mock.Of<ICaseRepository>(), Mock.Of<IUserRepository>());

        var result = await handler.Handle(new GetPendingDonationsQuery(), CancellationToken.None);

        var dto = result.Data!.Single();
        Assert.Equal(donation.ConfirmDeadline, dto.ConfirmDeadline);
        Assert.Equal(72, dto.HoursLeftToConfirm);
        Assert.False(dto.IsExpired);
        Assert.Null(dto.ExtendedAt);
    }
}
