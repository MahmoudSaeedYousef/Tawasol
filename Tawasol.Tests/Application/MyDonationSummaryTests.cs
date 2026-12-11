using Moq;
using Tawasol.Application.Features.Donations.Queries.GetMyDonationSummary;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// ملخص «أثري»: الزكاة منفصلة عن الصدقة عن التشغيل، والمؤكد منفصل عن المعلق.
public class MyDonationSummaryTests
{
    private static Donation Verified(Guid donorId, decimal amount, DonationPurpose purpose, bool onCase = true)
    {
        var donation = onCase
            ? Donation.CreateFinancial(donorId, amount, proofPictureUrl: null, caseId: Guid.NewGuid(), purpose: purpose)
            : Donation.CreateFinancial(donorId, amount, proofPictureUrl: null, walletId: Guid.NewGuid(), purpose: purpose);

        donation.Verify();
        return donation;
    }

    [Fact]
    public async Task The_summary_keeps_zakat_separate_from_sadaqa_and_operations()
    {
        var donorId = Guid.NewGuid();

        var zakat = Verified(donorId, 500m, DonationPurpose.ZakatMal);
        var sadaqa = Verified(donorId, 300m, DonationPurpose.Sadaqa);
        var operations = Verified(donorId, 200m, DonationPurpose.PlatformOperations, onCase: false);

        // تبرع زكاة فطر لسه معلق: بيتحسب في المعلق بس
        var pendingFitr = Donation.CreateFinancial(
            donorId, 100m, proofPictureUrl: null, walletId: Guid.NewGuid(), purpose: DonationPurpose.ZakatFitr);

        var repository = new Mock<IDonationRepository>();
        repository
            .Setup(r => r.GetByDonorIdAsync(donorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Donation> { zakat, sadaqa, operations, pendingFitr });

        var result = await new GetMyDonationSummaryQueryHandler(repository.Object)
            .Handle(new GetMyDonationSummaryQuery(donorId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var summary = result.Data!;

        Assert.Equal(4, summary.Purposes.Count);
        Assert.Equal(500m, summary.ZakatTotal);
        Assert.Equal(300m, summary.SadaqaTotal);
        Assert.Equal(200m, summary.PlatformOperationsTotal);
        Assert.Equal(1000m, summary.GrandTotal);
        Assert.Equal(3, summary.DonationsCount);
        Assert.Equal(1, summary.PendingCount);

        var fitr = summary.Purposes.Single(p => p.Purpose == nameof(DonationPurpose.ZakatFitr));
        Assert.Equal(0, fitr.Count);
        Assert.Equal(0m, fitr.Total);
        Assert.Equal(1, fitr.PendingCount);
        Assert.Equal(100m, fitr.PendingTotal);
    }

    [Fact]
    public async Task A_donor_without_donations_gets_zeros()
    {
        var donorId = Guid.NewGuid();

        var repository = new Mock<IDonationRepository>();
        repository
            .Setup(r => r.GetByDonorIdAsync(donorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Donation>());

        var result = await new GetMyDonationSummaryQueryHandler(repository.Object)
            .Handle(new GetMyDonationSummaryQuery(donorId), CancellationToken.None);

        var summary = result.Data!;
        Assert.Equal(4, summary.Purposes.Count);
        Assert.Equal(0m, summary.GrandTotal);
        Assert.Equal(0, summary.DonationsCount);
        Assert.Equal(0, summary.PendingCount);
    }
}
