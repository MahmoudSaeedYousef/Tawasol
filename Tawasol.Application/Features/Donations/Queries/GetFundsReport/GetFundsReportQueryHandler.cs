using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetFundsReport;

public class GetFundsReportQueryHandler(
    IWalletRepository walletRepository,
    ITransactionRepository transactionRepository,
    IDonationRepository donationRepository)
    : IRequestHandler<GetFundsReportQuery, Result<FundsReportDto>>
{
    // نفس ترتيب ملخص المستخدم: الأربعة الأولى زي ما هي، والجديد بعدهم
    private static readonly DonationPurpose[] Purposes =
    [
        DonationPurpose.ZakatMal,
        DonationPurpose.ZakatFitr,
        DonationPurpose.Sadaqa,
        DonationPurpose.PlatformOperations,
        DonationPurpose.Feeding,
        DonationPurpose.KaffaratYameen
    ];

    public async Task<Result<FundsReportDto>> Handle(GetFundsReportQuery request, CancellationToken ct)
    {
        var wallets = await walletRepository.GetAllAsync(ct);
        var transactions = await transactionRepository.GetAllAsync(ct: ct);

        var report = new FundsReportDto();

        foreach (var wallet in wallets.OrderBy(w => (int)w.Category))
        {
            var walletTransactions = transactions.Where(t => t.WalletId == wallet.Id).ToList();

            report.Wallets.Add(new WalletBalanceDto
            {
                Category = wallet.Category.ToString(),
                Balance = wallet.Balance,
                TotalIn = walletTransactions.Where(t => t.Type == TransactionType.Credit).Sum(t => t.Amount),
                TotalOut = walletTransactions.Where(t => t.Type == TransactionType.Debit).Sum(t => t.Amount)
            });
        }

        decimal BalanceOf(WalletCategory category) =>
            report.Wallets.SingleOrDefault(w => w.Category == category.ToString())?.Balance ?? 0;

        // الزكاة والتشغيل كل واحد في سطر لوحده، ومفيش دمج بينهم
        report.ZakatBalance = BalanceOf(WalletCategory.ZakatFund);
        report.SadaqaBalance = BalanceOf(WalletCategory.SadaqaFund);
        report.OperationsBalance = BalanceOf(WalletCategory.OperationsFund);
        report.CasesBalance = BalanceOf(WalletCategory.CasesFund);
        report.TotalBalance = report.Wallets.Sum(w => w.Balance);

        // تفصيل التبرعات بالغرض: المؤكد والمعلّق، كل واحد لوحده
        var verifiedFinancial = (await donationRepository.GetByStatusAsync(DonationStatus.Verified, ct))
            .Where(d => d.Type == DonationType.Financial)
            .ToList();

        var pendingFinancial = (await donationRepository.GetByStatusAsync(DonationStatus.Pending, ct))
            .Where(d => d.Type == DonationType.Financial)
            .ToList();

        foreach (var purpose in Purposes)
        {
            var forPurpose = verifiedFinancial.Where(d => d.DonationPurpose == purpose).ToList();
            var pendingForPurpose = pendingFinancial.Where(d => d.DonationPurpose == purpose).ToList();

            report.DonationsByPurpose.Add(new DonationPurposeSummaryDto
            {
                Purpose = purpose.ToString(),
                Count = forPurpose.Count,
                Total = forPurpose.Sum(d => d.Amount ?? 0),
                PendingCount = pendingForPurpose.Count,
                PendingTotal = pendingForPurpose.Sum(d => d.Amount ?? 0)
            });
        }

        return Result<FundsReportDto>.Success(report);
    }
}
