using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Models;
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
        var statusesToQuery = request.Statuses.Count != 0
            ? request.Statuses 
            : new List<CaseStatus> { CaseStatus.Published };

        var result = await caseRepository.GetCasesPagedAsync(
            statusesToQuery,
            request.SearchTerm,
            request.CategoryFilter,
            request.isUrgent,
            request.Pagination.PageNumber,
            request.Pagination.PageSize,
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
                    donationDto.DonorName = donorName;
                    return donationDto;
                }).ToList();
            }

            return caseDto;
        }).ToList();
        
        return PagedResult<CaseResponseDto>.Success(
            data,
            result.TotalCount,
            request.Pagination.PageNumber,
            request.Pagination.PageSize);
    }
}
