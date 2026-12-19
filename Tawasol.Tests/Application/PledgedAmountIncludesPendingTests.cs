using AutoMapper;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Queries.GetCaseById;
using Tawasol.Application.Features.Cases.Queries.GetCases;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Application.Mappings;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// pledgedAmount لازم يشمل التبرعات المعلقة — حتى اللي اتعملت قبل الميزة
// (العمود فاضي عندها)، ومفيش منع لتبرع تاني معلق لنفس المستخدم.
public class PledgedAmountIncludesPendingTests
{
    private static readonly IMapper Mapper = new MapperConfiguration(cfg => cfg.AddProfile<CaseMappingProfile>())
        .CreateMapper();


    // قناة دفع مفعّلة إجبارية في كل تبرع مالي
    private static readonly TransferMethod Channel = new(
        TransferMethodKinds.VodafoneCash, "01000000000", "اسم تجريبي", 1);

    private static ITransferMethodRepository ChannelRepository()
    {
        var repository = new Mock<ITransferMethodRepository>();
        repository
            .Setup(r => r.GetByIdAsync(Channel.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Channel);
        return repository.Object;
    }

    private static Case PublishedCase(decimal target = 60000m)
    {
        var @case = new Case("حالة", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static Donation PendingDonation(Case @case, decimal amount, DonationStatus status = DonationStatus.Pending)
    {
        var donation = Donation.CreateFinancial(Guid.NewGuid(), amount, proofPictureUrl: null, caseId: @case.Id);
        if (status == DonationStatus.Verified) donation.Verify();
        if (status == DonationStatus.Rejected) donation.Reject("سبب الرفض");
        @case.Donations.Add(donation);
        return donation;
    }

    [Fact]
    public void The_pledged_amount_is_computed_from_the_pending_donations()
    {
        var @case = PublishedCase();
        PendingDonation(@case, 200m);
        PendingDonation(@case, 100m);
        PendingDonation(@case, 500m, DonationStatus.Verified);
        PendingDonation(@case, 50m, DonationStatus.Rejected);

        Assert.Equal(300m, @case.PledgedAmountFromDonations);
    }

    [Fact]
    public void Fixing_the_stored_amount_refuses_negative_values()
    {
        var @case = PublishedCase();

        Assert.Throws<DomainException>(() => @case.SetPledgedAmount(-1m));
        @case.SetPledgedAmount(250m);
        Assert.Equal(250m, @case.PledgedAmount);
    }

    [Fact]
    public async Task The_case_list_shows_the_pending_donation_even_when_the_column_is_empty()
    {
        var @case = PublishedCase();
        PendingDonation(@case, 200m); // العمود لسه 0

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetCasesPagedAsync(
                It.IsAny<List<CaseStatus>>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<Case> { @case }, 1));

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<User>());

        var handler = new GetCasesQueryHandler(cases.Object, users.Object, Mapper);
        var result = await handler.Handle(new GetCasesQuery(
            [CaseStatus.Published], string.Empty, "0", null,
            new PaginationParams(1, 10)), CancellationToken.None);

        Assert.Equal(200m, result.Data!.Single().PledgedAmount);
    }

    [Fact]
    public async Task The_case_details_show_the_pending_donation_even_when_the_column_is_empty()
    {
        var @case = PublishedCase();
        PendingDonation(@case, 200m);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User>());

        var handler = new GetCaseByIdQueryHandler(cases.Object, users.Object, Mapper);
        var result = await handler.Handle(new GetCaseByIdQuery(@case.Id), CancellationToken.None);

        Assert.Equal(200m, result.Data!.PledgedAmount);
    }

    [Fact]
    public async Task A_second_pending_donation_from_the_same_donor_is_allowed()
    {
        var @case = PublishedCase();
        var donorId = Guid.NewGuid();
        var first = PendingDonation(@case, 200m);

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(200m);
        donations.Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var handler = new DonateCommandHandler(
            donations.Object, cases.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<IFileService>(), Mock.Of<ICaseUpdateService>(),
            Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            transferMethodRepository: ChannelRepository());

        var result = await handler.Handle(
            new DonateCommand(donorId, 100m, @case.Id, ProofImage: null, TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(300m, @case.PledgedAmount); // العمود اتصلح من التبرعات
        donations.Verify(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_gate_counts_the_pending_donations_that_the_column_missed_and_records_awaiting_choice()
    {
        var @case = PublishedCase(target: 1000m);
        PendingDonation(@case, 900m); // العمود 0، والداتابيز فيها 900

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(900m);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var handler = new DonateCommandHandler(
            donations.Object, cases.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<IFileService>(), Mock.Of<ICaseUpdateService>(),
            Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            transferMethodRepository: ChannelRepository());

        var result = await handler.Handle(
            new DonateCommand(Guid.NewGuid(), 200m, @case.Id, ProofImage: null, TransferMethodId: Channel.Id), CancellationToken.None);

        // البوابة شافت المعلّق فالمبلغ ما كفاش: الطلب بيتسجل
        // محتاج اختيار المتبرع بكود، ومش بيتحسب على الحالة.
        Assert.True(result.IsSuccess);
        var confirmation = Assert.IsType<
            Tawasol.Application.Common.Models.DonationConfirmationResult>(result);
        Assert.True(confirmation.NeedsDonorChoice);
        Assert.Equal("AMOUNT_EXCEEDS_AVAILABLE", confirmation.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(confirmation.ReferenceCode));
        donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.CaseId == null
                && d.SurplusIntendedCaseId == @case.Id),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
