using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Queries.GetCases;

public class GetCasesQueryHandler(
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    IMapper mapper)
    : IRequestHandler<GetCasesQuery, PagedResult<CaseResponseDto>>
{
    public async Task<PagedResult<CaseResponseDto>> Handle(GetCasesQuery request, CancellationToken ct)
    {
        // الطلبات اللي أنشأها المستخدم بنفسه: صاحب الحالة بيشوفها بأي status، فمفيش فحص status هنا
        if (!request.OwnerId.HasValue
            && request.Statuses.Any(s => !CaseAccess.CanViewStatus(s, request.ViewerRole)))
            return PagedResult<CaseResponseDto>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بعرض هذه الحالات.");

        var statusesToQuery = request.Statuses.Count != 0
            ? request.Statuses 
            : request.OwnerId.HasValue
                ? new List<CaseStatus>() // حالاتي: كل الحالات بأي status
                : new List<CaseStatus> { CaseStatus.Published };

        var result = await caseRepository.GetCasesPagedAsync(
            statusesToQuery,
            request.SearchTerm,
            request.CategoryFilter,
            request.isUrgent,
            request.Pagination.PageNumber,
            request.Pagination.PageSize,
            request.OwnerId,
            request.ViewerId,
            request.ViewerRole,
            request.SortBy,
            ct);

        var creatorIds = result.Cases.Select(c => c.CreatedBy);
        var donorIds = result.Cases.SelectMany(c => c.Donations.Select(d => d.DonorId));
        
        var allRequiredUserIds = creatorIds.Concat(donorIds).Distinct().ToList();

        var usersList = await userRepository.GetAllAsync(ct); 
        var usersMap = usersList
            .Where(u => allRequiredUserIds.Contains(u.Id))
            .ToDictionary(u => u.Id, u => u.FullName);

        var data = result.Cases.Select(c => 
        {
            var caseDto = mapper.Map<CaseResponseDto>(c);

            // عدد المتبرعين المختلفين: نفس المتبرع أكتر من مرة بيتحسب مرة.
            caseDto.DonorsCount = c.Donations.Select(d => d.DonorId).Distinct().Count();

            // المتعهد بيه من التبرعات المعلقة نفسها، عشان يشمل أي تبرع قديم
            caseDto.PledgedAmount = c.PledgedAmountFromDonations;
            
            caseDto.CreatorName = usersMap.TryGetValue(c.CreatedBy, out var creatorName) 
                ? creatorName 
                : "مستخدم غير معروف";

            if (caseDto.Donations.Count != 0)
            {
                caseDto.Donations = caseDto.Donations.Select(donationDto => 
                {
                    var donorName = usersMap.TryGetValue(donationDto.DonorId, out var name) 
                        ? name 
                        : "فاعل خير";

                    // نفس قاعدة التفاصيل: الحقيقي للحكيم ولصاحب التبرع، والبديل لغيرهما
                    donationDto.DonorName = DonorVisibility.ResolveName(
                        donationDto.IsAnonymous,
                        donorName,
                        donationDto.Type == DonationType.InKind,
                        donationDto.DonorId,
                        request.ViewerId,
                        request.ViewerRole);
                    return donationDto;
                }).ToList();
            }

            // نفس حجب شاشة التفاصيل: الكارت في القوايم بيعرض اسم المستفيد كمان.
            if (!CaseVisibility.SeesRealValues(request.ViewerRole))
                CaseVisibility.Mask(caseDto);

            return caseDto;
        }).ToList();
        
        return PagedResult<CaseResponseDto>.Success(
            data,
            result.TotalCount,
            request.Pagination.PageNumber,
            request.Pagination.PageSize);
    }
}
