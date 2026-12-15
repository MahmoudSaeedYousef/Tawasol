using Moq;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Features.Donations.Queries.GetFundsReport;
using Tawasol.Application.Features.Donations.Queries.GetMyDonationSummary;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Application;

// الغرضين الجداد: إطعام وكفارة يمين. صدقة في الخزنة، وبيظهروا في التفصيل
// ويدخلوا في إجمالي الصدقة.
public class DonationPurposesTests
{
    public static TheoryData<DonationPurpose> NewPurposes => new()
    {
        DonationPurpose.Feeding,
        DonationPurpose.KaffaratYameen
    };

    [Theory]
    [MemberData(nameof(NewPurposes))]
    public void The_new_purposes_go_to_the_cases_wallet_when_the_donation_is_on_a_case(DonationPurpose purpose)
    {
        Assert.Equal(WalletCategory.CasesFund, WalletRouting.For(purpose, hasCase: true));
    }

    [Theory]
    [MemberData(nameof(NewPurposes))]
    public void The_new_purposes_go_to_the_sadaqa_wallet_when_there_is_no_case(DonationPurpose purpose)
    {
        Assert.Equal(WalletCategory.SadaqaFund, WalletRouting.For(purpose, hasCase: false));
    }

    [Fact]
    public void The_existing_purposes_route_the_same_as_before()
    {
        Assert.Equal(WalletCategory.ZakatFund, WalletRouting.For(DonationPurpose.ZakatMal, hasCase: true));
        Assert.Equal(WalletCategory.ZakatFund, WalletRouting.For(DonationPurpose.ZakatFitr, hasCase: false));
        Assert.Equal(WalletCategory.OperationsFund, WalletRouting.For(DonationPurpose.PlatformOperations, hasCase: false));
        Assert.Equal(WalletCategory.SadaqaFund, WalletRouting.For(DonationPurpose.Sadaqa, hasCase: false));
        Assert.Equal(WalletCategory.CasesFund, WalletRouting.For(DonationPurpose.Sadaqa, hasCase: true));
    }

    private static Donation Verified(Guid donorId, decimal amount, DonationPurpose purpose)
    {
        var donation = Donation.CreateFinancial(
            donorId, amount, proofPictureUrl: null, walletId: Guid.NewGuid(), purpose: purpose);
        donation.Verify();
        return donation;
    }

    [Fact]
    public async Task The_donor_summary_shows_the_new_purposes_and_counts_them_in_the_sadaqa_total()
    {
        var donorId = Guid.NewGuid();

        var donations = new List<Donation>
        {
            Verified(donorId, 150m, DonationPurpose.Feeding),
            Verified(donorId, 25m, DonationPurpose.KaffaratYameen),
            Verified(donorId, 100m, DonationPurpose.Sadaqa),
            Verified(donorId, 500m, DonationPurpose.ZakatMal)
        };

        var repository = new Mock<IDonationRepository>();
        repository.Setup(r => r.GetByDonorIdAsync(donorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donations);

        var result = await new GetMyDonationSummaryQueryHandler(repository.Object)
            .Handle(new GetMyDonationSummaryQuery(donorId), CancellationToken.None);

        var summary = result.Data!;

        Assert.Equal(6, summary.Purposes.Count);
        Assert.Equal(150m, summary.Purposes.Single(p => p.Purpose == nameof(DonationPurpose.Feeding)).Total);
        Assert.Equal(25m, summary.Purposes.Single(p => p.Purpose == nameof(DonationPurpose.KaffaratYameen)).Total);

        // إجمالي الصدقة بكل أغراضها، والإجمالي الكلي مساوي لمجموع السطور
        Assert.Equal(275m, summary.SadaqaTotal);
        Assert.Equal(500m, summary.ZakatTotal);
        Assert.Equal(775m, summary.GrandTotal);
        Assert.Equal(summary.Purposes.Sum(p => p.Total), summary.GrandTotal);
    }

    [Fact]
    public async Task The_funds_report_lists_the_new_purposes()
    {
        var donations = new List<Donation>
        {
            Verified(Guid.NewGuid(), 150m, DonationPurpose.Feeding),
            Verified(Guid.NewGuid(), 25m, DonationPurpose.KaffaratYameen)
        };

        var wallets = new Mock<IWalletRepository>();
        wallets.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Wallet>());

        var transactions = new Mock<ITransactionRepository>();
        transactions.Setup(r => r.GetAllAsync(
                It.IsAny<System.Linq.Expressions.Expression<Func<Transaction, bool>>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Transaction>());

        var donationRepository = new Mock<IDonationRepository>();
        donationRepository.Setup(r => r.GetByStatusAsync(DonationStatus.Verified, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donations);
        donationRepository.Setup(r => r.GetByStatusAsync(DonationStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Donation>());

        var result = await new GetFundsReportQueryHandler(
                wallets.Object, transactions.Object, donationRepository.Object)
            .Handle(new GetFundsReportQuery(), CancellationToken.None);

        var report = result.Data!;

        Assert.Equal(6, report.DonationsByPurpose.Count);
        Assert.Equal(150m, report.DonationsByPurpose.Single(p => p.Purpose == nameof(DonationPurpose.Feeding)).Total);
        Assert.Equal(25m, report.DonationsByPurpose.Single(p => p.Purpose == nameof(DonationPurpose.KaffaratYameen)).Total);
    }

    [Fact]
    public void The_new_purposes_keep_their_explicit_numbers()
    {
        // الأرقام محفوظة في الداتابيز، فالقيم القديمة ممنوع تتغير
        Assert.Equal(1, (int)DonationPurpose.ZakatMal);
        Assert.Equal(2, (int)DonationPurpose.ZakatFitr);
        Assert.Equal(3, (int)DonationPurpose.Sadaqa);
        Assert.Equal(4, (int)DonationPurpose.PlatformOperations);
        Assert.Equal(5, (int)DonationPurpose.Feeding);
        Assert.Equal(6, (int)DonationPurpose.KaffaratYameen);
    }

    public static TheoryData<DonationPurpose> AllPurposes => new()
    {
        DonationPurpose.ZakatMal, DonationPurpose.ZakatFitr, DonationPurpose.Sadaqa,
        DonationPurpose.PlatformOperations, DonationPurpose.Feeding, DonationPurpose.KaffaratYameen
    };

    [Theory]
    [MemberData(nameof(AllPurposes))]
    public void Every_known_purpose_parses_and_is_stored_as_chosen(DonationPurpose purpose)
    {
        Assert.True(DonationPurposeParser.TryParse(purpose.ToString(), out var parsed));
        Assert.Equal(purpose, parsed);
        var donation = Donation.CreateFinancial(
            Guid.NewGuid(), 100m, proofPictureUrl: null, walletId: Guid.NewGuid(), purpose: parsed);
        Assert.Equal(purpose, donation.DonationPurpose);
        var guest = Donation.CreateGuest(100m, null, "ABC234", purpose: parsed);
        Assert.Equal(purpose, guest.DonationPurpose);
    }

    [Fact]
    public void An_unknown_purpose_is_rejected_not_turned_into_sadaqa()
    {
        Assert.False(DonationPurposeParser.TryParse("Education", out _));
        Assert.False(DonationPurposeParser.TryParse("99", out _));
        Assert.True(DonationPurposeParser.TryParse(null, out var fallback));
        Assert.Equal(DonationPurpose.Sadaqa, fallback);
    }
}
