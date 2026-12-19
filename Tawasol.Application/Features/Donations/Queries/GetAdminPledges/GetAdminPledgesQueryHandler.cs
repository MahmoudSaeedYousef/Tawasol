using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetAdminPledges;

// صف «التعهدات» في الإدارة: كل التعهدات العينية وحالة كل تعهد، زي صفحة
// التبرعات. المنتظر قرار الحكيم مكانه صفحة المراجعة (pending-pledges)،
// ودي القائمة الشاملة. الحكيم بس — الباحث مالوش وصول.
public class GetAdminPledgesQueryHandler(
    IInKindDonationRepository inKindDonationRepository,
    ICaseItemRepository caseItemRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository)
    : IRequestHandler<GetAdminPledgesQuery, Result<List<AdminPledgeDto>>>
{
    // الحالات اللي الفلتر بيقبلها بالاسم، وهي حالات التعهد كلها.
    // أي قيمة تانية بتترفض، عشان العقد مع الموبايل والويب يفضل ثابت.
    private static readonly DonationStatus[] FilterableStatuses =
    [
        DonationStatus.Pending,
        DonationStatus.Verified,
        DonationStatus.Delivered,
        DonationStatus.Rejected,
        DonationStatus.Cancelled
    ];

    public async Task<Result<List<AdminPledgeDto>>> Handle(
        GetAdminPledgesQuery request, CancellationToken ct)
    {
        // الصلاحية بتتأكد هنا كمان، مش في الـ endpoint بس، عشان أي مسار
        // تاني يوصل للاستعلام ده مايعديش من غير حكيم.
        var roles = await userRepository.GetRolesAsync(request.RequesterId, ct);
        if (!roles.Any(CaseAccess.IsHakim))
            return Result<List<AdminPledgeDto>>.Failure(
                CaseAccess.ForbiddenError, "صفحة التعهدات للحكيم بس.");

        if (!TryParseStatus(request.Status, out var status))
            return Result<List<AdminPledgeDto>>.Failure(
                "الحالة لازم تكون Pending أو Verified أو Delivered أو Rejected أو Cancelled.");

        var all = await inKindDonationRepository.GetAllAsync(null, ct);

        // الأحدث أولاً، والفلتر على الحالة لو اتبعتت
        var pledges = all
            .Where(p => status is null || p.Status == status.Value)
            .OrderByDescending(p => p.CreatedAt)
            .ToList();

        // أسماء المتعهدين مرة واحدة، مش تعهد تعهد
        var donorIds = pledges.Select(p => p.DonorId).Distinct().ToList();
        var donorNames = donorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await userRepository.GetByIdsAsync(donorIds, ct))
                .ToDictionary(u => u.Id, u => u.FullName);

        // البنود والحالات بتتكرر بين التعهدات، فبتتقرأ مرة واحدة لكل واحد
        var items = new Dictionary<Guid, CaseItem?>();
        var cases = new Dictionary<Guid, Case?>();

        var dtos = new List<AdminPledgeDto>();
        foreach (var pledge in pledges)
        {
            if (!items.TryGetValue(pledge.CaseItemId, out var item))
            {
                item = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
                items[pledge.CaseItemId] = item;
            }

            Case? @case = null;
            if (item is not null && !cases.TryGetValue(item.CaseId, out @case))
            {
                @case = await caseRepository.GetByIdAsync(item.CaseId, ct);
                cases[item.CaseId] = @case;
            }

            dtos.Add(new AdminPledgeDto
            {
                Id = pledge.Id,
                ReferenceCode = pledge.ReferenceCode,
                CaseId = item?.CaseId ?? Guid.Empty,
                CaseItemId = pledge.CaseItemId,
                CaseTitle = @case?.Title ?? "حالة غير معروفة",
                ItemName = item?.Name ?? "عنصر غير معروف",
                Quantity = pledge.Quantity,
                Condition = pledge.ItemCondition.ToString(),
                EvidencePhotoUrl = pledge.EvidencePhotoUrl,
                DonorId = pledge.DonorId,
                DonorName = donorNames.TryGetValue(pledge.DonorId, out var donorName)
                    && !string.IsNullOrWhiteSpace(donorName)
                    ? donorName
                    : "متبرع",
                IsAnonymous = pledge.IsAnonymous,
                Status = pledge.Status.ToString(),
                RejectionReason = pledge.RejectionReason,
                ProofPhotoUrl = pledge.ProofPhotoUrl,
                ProofSubmittedAt = pledge.ProofSubmittedAt,
                ProofDeadline = pledge.ProofDeadline,
                CreatedAt = pledge.CreatedAt
            });
        }

        return Result<List<AdminPledgeDto>>.Success(dtos);
    }

    // الفاضي = من غير فلتر. الاسم بس هو المقبول (من غير حساسية لحالة
    // الحروف)، والأرقام أو أي اسم بره القائمة بتترفض.
    private static bool TryParseStatus(string? raw, out DonationStatus? value)
    {
        value = null;

        if (string.IsNullOrWhiteSpace(raw))
            return true;

        var name = raw.Trim();
        foreach (var candidate in FilterableStatuses)
        {
            if (string.Equals(candidate.ToString(), name, StringComparison.OrdinalIgnoreCase))
            {
                value = candidate;
                return true;
            }
        }

        return false;
    }
}
