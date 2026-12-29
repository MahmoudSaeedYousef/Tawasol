using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetPendingPledges;

public class GetPendingPledgesQueryHandler(
    IInKindDonationRepository inKindDonationRepository,
    ICaseItemRepository caseItemRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository)
    : IRequestHandler<GetPendingPledgesQuery, Result<List<PendingPledgeDto>>>
{
    public async Task<Result<List<PendingPledgeDto>>> Handle(GetPendingPledgesQuery request, CancellationToken ct)
    {
        var pendingPledges = await inKindDonationRepository.GetAllAsync(d => d.Status == DonationStatus.Pending, ct);
        var dtos = new List<PendingPledgeDto>();

        // الأقدم الأول، لأنه مستني من أطول وقت
        foreach (var pledge in pendingPledges.OrderByDescending(d => d.CreatedAt))
        {
            var item = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
            var @case = item == null ? null : await caseRepository.GetByIdAsync(item.CaseId, ct);
            var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);

            dtos.Add(new PendingPledgeDto
            {
                Id = pledge.Id,
                CaseId = item?.CaseId ?? Guid.Empty,
                CaseItemId = pledge.CaseItemId,
                CaseTitle = @case?.Title ?? "حالة غير معروفة",
                ItemName = item?.Name ?? "عنصر غير معروف",
                Quantity = pledge.Quantity,
                Condition = pledge.ItemCondition.ToString(),
                EvidencePhotoUrl = pledge.EvidencePhotoUrl,
                DonorId = pledge.DonorId,
                DonorName = donor?.FullName ?? "متبرع",
                IsAnonymous = pledge.IsAnonymous,
                ItemTargetAmount = item?.TargetAmount ?? 0,
                ItemPledgedAmount = item?.PledgedAmount ?? 0,
                ItemRemainingAmount = item?.RemainingAmount ?? 0,
                CreatedAt = pledge.CreatedAt,
                // مهمل للتوافق: مفيش إلغاء تلقائي للتعهد المعلّق
                HoursLeftBeforeAutoCancel = 0
            });
        }

        return Result<List<PendingPledgeDto>>.Success(dtos);
    }
}
