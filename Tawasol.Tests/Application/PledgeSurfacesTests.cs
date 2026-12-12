using AutoMapper;
using Moq;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Donations.Queries.GetDonorHistory;
using Tawasol.Application.Mappings;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// المتعهد بيه والمهلة بيوصلوا للموبايل: في رد الحالة، وفي سجل المتبرع
public class PledgeSurfacesTests
{
    private static readonly IMapper Mapper = new MapperConfiguration(cfg => cfg.AddProfile<CaseMappingProfile>())
        .CreateMapper();

    private static Case PublishedCase(decimal target = 1000m)
    {
        var @case = new Case("حالة", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Fact]
    public void The_case_response_carries_the_pledged_amount_and_the_awaiting_flag()
    {
        var @case = PublishedCase(target: 500m);
        @case.AddPledge(500m);

        var dto = Mapper.Map<CaseResponseDto>(@case);

        Assert.Equal(500m, dto.PledgedAmount);
        Assert.Equal(0m, dto.RemainingToPledge);
        Assert.True(dto.IsAwaitingConfirmation);
    }

    [Fact]
    public void A_partially_pledged_case_reports_the_remaining()
    {
        var @case = PublishedCase(target: 1000m);
        @case.AddPledge(300m);

        var dto = Mapper.Map<CaseResponseDto>(@case);

        Assert.Equal(300m, dto.PledgedAmount);
        Assert.Equal(700m, dto.RemainingToPledge);
        Assert.False(dto.IsAwaitingConfirmation);
    }


    [Fact]
    public async Task The_donor_history_shows_the_deadline_of_a_pending_pledge()
    {
        var donor = new User("محمود", "01000000000");
        var donation = Donation.CreateFinancial(donor.Id, 500m, proofPictureUrl: null, caseId: Guid.NewGuid());
        donation.StartConfirmationWindow();

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByDonorIdAsync(donor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Donation> { donation });

        var inKind = new Mock<IInKindDonationRepository>();
        inKind.Setup(r => r.GetByDonorIdAsync(donor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<InKindDonation>());

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(donor.Id, It.IsAny<CancellationToken>())).ReturnsAsync(donor);

        var handler = new GetDonorHistoryQueryHandler(
            donations.Object, inKind.Object, Mock.Of<ICaseRepository>(), Mock.Of<ICaseItemRepository>(), users.Object);

        var result = await handler.Handle(new GetDonorHistoryQuery(donor.Id), CancellationToken.None);

        var row = result.Data!.Single();
        Assert.NotNull(row.ConfirmDeadline);
        Assert.Equal(72, row.HoursLeftToConfirm);
    }

    [Fact]
    public async Task A_confirmed_donation_shows_no_deadline_in_the_history()
    {
        var donor = new User("محمود", "01000000000");
        var donation = Donation.CreateFinancial(donor.Id, 500m, proofPictureUrl: null, caseId: Guid.NewGuid());
        donation.StartConfirmationWindow();
        donation.Verify();

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByDonorIdAsync(donor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Donation> { donation });

        var inKind = new Mock<IInKindDonationRepository>();
        inKind.Setup(r => r.GetByDonorIdAsync(donor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<InKindDonation>());

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(donor.Id, It.IsAny<CancellationToken>())).ReturnsAsync(donor);

        var handler = new GetDonorHistoryQueryHandler(
            donations.Object, inKind.Object, Mock.Of<ICaseRepository>(), Mock.Of<ICaseItemRepository>(), users.Object);

        var result = await handler.Handle(new GetDonorHistoryQuery(donor.Id), CancellationToken.None);

        var row = result.Data!.Single();
        Assert.Null(row.ConfirmDeadline);
        Assert.Null(row.HoursLeftToConfirm);
    }
}
