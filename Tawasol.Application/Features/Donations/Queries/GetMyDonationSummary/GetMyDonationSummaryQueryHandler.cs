using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetMyDonationSummary;

public class GetMyDonationSummaryQueryHandler(IDonationRepository donationRepository)
    : IRequestHandler<GetMyDonationSummaryQuery, Result<MyDonationSummaryDto>>
{
    // ترتيب الأغراض ثابت في الرد، والأربعة الأولى بمكانهم زي الأول عشان
    // الموبايل مايتأثرش، والأغراض الجديدة بتتضاف بعدهم
    private static readonly DonationPurpose[] Purposes =
    [
        DonationPurpose.ZakatMal,
        DonationPurpose.ZakatFitr,
        DonationPurpose.Sadaqa,
        DonationPurpose.PlatformOperations,
        DonationPurpose.Feeding,
        DonationPurpose.KaffaratYameen
    ];

    public async Task<Result<MyDonationSummaryDto>> Handle(GetMyDonationSummaryQuery request, CancellationToken ct)
    {
        var donations = await donationRepository.GetByDonorIdAsync(request.DonorId, ct);

        // التبرعات المالية بس: الغرض مالوش معنى في التعهد العيني
        var financial = donations.Where(d => d.Type == DonationType.Financial).ToList();

        var summary = new MyDonationSummaryDto();

        foreach (var purpose in Purposes)
        {
            var forPurpose = financial.Where(d => d.DonationPurpose == purpose).ToList();
            var verified = forPurpose.Where(d => d.Status == DonationStatus.Verified).ToList();
            var pending = forPurpose.Where(d => d.Status == DonationStatus.Pending).ToList();

            summary.Purposes.Add(new DonationPurposeSummaryDto
            {
                Purpose = purpose.ToString(),
                Count = verified.Count,
                Total = verified.Sum(d => d.Amount ?? 0),
                PendingCount = pending.Count,
                PendingTotal = pending.Sum(d => d.Amount ?? 0)
            });
        }

        decimal TotalOf(DonationPurpose purpose) =>
            summary.Purposes.Single(p => p.Purpose == purpose.ToString()).Total;

        summary.ZakatTotal = TotalOf(DonationPurpose.ZakatMal) + TotalOf(DonationPurpose.ZakatFitr);

        // الصدقة بأغراضها: الصدقة العادية + إطعام + كفارة يمين، عشان الإجمالي
        // يفضل مساوي مجموع السطور اللي الموبايل بيعرضها
        summary.SadaqaTotal =
            TotalOf(DonationPurpose.Sadaqa)
            + TotalOf(DonationPurpose.Feeding)
            + TotalOf(DonationPurpose.KaffaratYameen);
        summary.PlatformOperationsTotal = TotalOf(DonationPurpose.PlatformOperations);
        summary.GrandTotal = summary.ZakatTotal + summary.SadaqaTotal + summary.PlatformOperationsTotal;
        summary.DonationsCount = summary.Purposes.Sum(p => p.Count);
        summary.PendingCount = summary.Purposes.Sum(p => p.PendingCount);

        return Result<MyDonationSummaryDto>.Success(summary);
    }
}
