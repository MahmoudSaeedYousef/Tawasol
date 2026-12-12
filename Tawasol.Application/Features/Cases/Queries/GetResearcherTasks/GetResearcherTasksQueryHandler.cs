using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Queries.GetResearcherTasks;

public class GetResearcherTasksQueryHandler(
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    IMapper mapper)
    : IRequestHandler<GetResearcherTasksQuery, Result<IEnumerable<CaseResponseDto>>>
{
    public async Task<Result<IEnumerable<CaseResponseDto>>> Handle(GetResearcherTasksQuery request, CancellationToken ct)
    {
        // الحالات المستنية تأكيد هوية صاحبها مش بتظهر للباحث ولا في قايمة مهامه
        var cases = (await caseRepository.GetCasesByStatusAsync(CaseStatus.Pending, ct))
            .Where(c => !c.IsAwaitingIdentity);

        var usersList = await userRepository.GetAllAsync(ct);
        var usersMap = usersList.ToDictionary(u => u.Id, u => u.FullName);

        var response = cases.Select(c =>
        {
            var caseDto = mapper.Map<CaseResponseDto>(c);
            caseDto.CreatorName = usersMap.TryGetValue(c.CreatedBy, out var creatorName)
                ? creatorName
                : "مستخدم غير معروف";
            return caseDto;
        }).ToList();

        return Result<IEnumerable<CaseResponseDto>>.Success(response);
    }
}
