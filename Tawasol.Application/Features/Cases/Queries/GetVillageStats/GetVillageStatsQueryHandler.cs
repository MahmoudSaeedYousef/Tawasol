using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Queries.GetVillageStats
{
    public class GetVillageStatsQueryHandler(ICaseRepository caseRepository)
        : IRequestHandler<GetVillageStatsQuery, Result<VillageStatsResponseDto>>
    {
        public async Task<Result<VillageStatsResponseDto>> Handle(GetVillageStatsQuery request, CancellationToken cancellationToken)
        {
            var deliveredItems = await caseRepository.GetVillageStatsAsync(cancellationToken: cancellationToken);

            var stats = new VillageStatsResponseDto
            {
                TotalDeliveredItems = deliveredItems.receivedItemCount,
                // الاسم متسايب زي ما هو عشان الموبايل بيقراه، والقيمة بقت عدد الحالات المكتملة (Fulfilled)
                TotalClosedCases = deliveredItems.fulfilledCasesCount,
                TotalDonationAmount = deliveredItems.totalDonationAmount
            };

            return Result<VillageStatsResponseDto>.Success(stats);
        }
    }
}
