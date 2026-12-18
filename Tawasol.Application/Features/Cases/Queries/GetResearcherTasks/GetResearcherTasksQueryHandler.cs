using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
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
        // مهام الباحث هي الحالات اللي الحكيم طلب بحثها (NeedsResearch) —
        // نفس قايمة «مهامي» في الموبايل وعدّاد طابور الباحث. كانت بتجيب
        // Pending (طابور «جديدة» عند الحكيم قبل طلب البحث)، فالحالة أول ما
        // الحكيم يطلب بحثها تختفي من مهام الباحث بدل ما تظهر.
        // مفيش حقل تكليف لباحث بعينه: طلب البحث لكل الباحثين.
        // والمعلّقة على تأكيد هوية صاحبها داخلة هنا لأن طلب البحث تكليف
        // صريح من الحكيم (CaseAccess.CanView بنفس القاعدة).
        var cases = await caseRepository.GetCasesByStatusAsync(CaseStatus.NeedsResearch, ct);

        var usersList = await userRepository.GetAllAsync(ct);
        var usersMap = usersList.ToDictionary(u => u.Id, u => u.FullName);

        var response = cases.Select(c =>
        {
            var caseDto = mapper.Map<CaseResponseDto>(c);
            caseDto.CreatorName = usersMap.TryGetValue(c.CreatedBy, out var creatorName)
                ? creatorName
                : "مستخدم غير معروف";

            // مهام الباحث حالات في مراحل البحث، فهو الباحث المسؤول
            // وبيشوف المستندات والتواصل؛ والحجب هنا بيشيل المحذوف
            // (مصدر الدخل وحالة السكن) من أي رد.
            CaseVisibility.Apply(caseDto, c, null, CaseAccess.ResearcherRole);
            return caseDto;
        }).ToList();

        return Result<IEnumerable<CaseResponseDto>>.Success(response);
    }
}
