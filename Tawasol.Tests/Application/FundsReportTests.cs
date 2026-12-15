using System.Linq.Expressions;
using Moq;
using Tawasol.Application.Features.Donations.Queries.GetFundsReport;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// تقرير الخزاين: كل خزنة في سطر، والزكاة منفصلة عن التشغيل، والداخل والخارج
// بيتحسبوا من سجل الحركات.
public class FundsReportTests
{
    private static GetFundsReportQueryHandler BuildHandler(
        Wallet[] wallets,
        Transaction[] transactions,
        List<Donation> verifiedDonations,
        List<Donation>? pendingDonations = null)
    {
        var walletRepository = new Mock<IWalletRepository>();
        walletRepository
            .Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallets);

        var transactionRepository = new Mock<ITransactionRepository>();
        transactionRepository
            .Setup(r => r.GetAllAsync(
                It.IsAny<Expression<Func<Transaction, bool>>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactions);

        var donationRepository = new Mock<IDonationRepository>();
        donationRepository
            .Setup(r => r.GetByStatusAsync(DonationStatus.Verified, It.IsAny<CancellationToken>()))
            .ReturnsAsync(verifiedDonations);
        donationRepository
            .Setup(r => r.GetByStatusAsync(DonationStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pendingDonations ?? []);

        return new GetFundsReportQueryHandler(
            walletRepository.Object, transactionRepository.Object, donationRepository.Object);
    }

    [Fact]
    public async Task Zakat_and_operations_stay_in_separate_wallets()
    {
        var zakatWallet = new Wallet(WalletCategory.ZakatFund);
        zakatWallet.Deposit(1000m);

        var operationsWallet = new Wallet(WalletCategory.OperationsFund);
        operationsWallet.Deposit(400m);
        operationsWallet.Withdraw(100m, WalletSpendPurpose.PlatformOperations);

        var transactions = new[]
        {
            new Transaction(zakatWallet.Id, 1000m, TransactionType.Credit, "إيداع زكاة"),
            new Transaction(operationsWallet.Id, 400m, TransactionType.Credit, "إيداع تشغيل"),
            new Transaction(operationsWallet.Id, 100m, TransactionType.Debit, "مصروف تشغيل")
        };

        var zakatDonation = Donation.CreateFinancial(
            Guid.NewGuid(), 1000m, proofPictureUrl: null, walletId: Guid.NewGuid(),
            purpose: DonationPurpose.ZakatMal);
        zakatDonation.Verify();

        var pendingZakat = Donation.CreateFinancial(
            Guid.NewGuid(), 250m, proofPictureUrl: null, walletId: Guid.NewGuid(),
            purpose: DonationPurpose.ZakatMal);

        var handler = BuildHandler(
            new[] { zakatWallet, operationsWallet }, transactions,
            new List<Donation> { zakatDonation }, new List<Donation> { pendingZakat });

        var result = await handler.Handle(new GetFundsReportQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var report = result.Data!;

        Assert.Equal(1000m, report.ZakatBalance);
        Assert.Equal(300m, report.OperationsBalance);
        Assert.Equal(1300m, report.TotalBalance);

        var zakatRow = report.Wallets.Single(w => w.Category == nameof(WalletCategory.ZakatFund));
        Assert.Equal(1000m, zakatRow.TotalIn);
        Assert.Equal(0m, zakatRow.TotalOut);

        var operationsRow = report.Wallets.Single(w => w.Category == nameof(WalletCategory.OperationsFund));
        Assert.Equal(400m, operationsRow.TotalIn);
        Assert.Equal(100m, operationsRow.TotalOut);

        var zakatPurpose = report.DonationsByPurpose.Single(p => p.Purpose == nameof(DonationPurpose.ZakatMal));
        Assert.Equal(1, zakatPurpose.Count);
        Assert.Equal(1000m, zakatPurpose.Total);
        Assert.Equal(1, zakatPurpose.PendingCount);
        Assert.Equal(250m, zakatPurpose.PendingTotal);
    }

    [Fact]
    public async Task An_empty_system_reports_zeros()
    {
        var handler = BuildHandler([], [], new List<Donation>());

        var result = await handler.Handle(new GetFundsReportQuery(), CancellationToken.None);

        var report = result.Data!;
        Assert.Empty(report.Wallets);
        Assert.Equal(0m, report.ZakatBalance);
        Assert.Equal(0m, report.OperationsBalance);
        Assert.Equal(0m, report.TotalBalance);
        Assert.Equal(6, report.DonationsByPurpose.Count);
    }
}
