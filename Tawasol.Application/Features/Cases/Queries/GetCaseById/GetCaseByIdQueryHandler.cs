using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Queries.GetCaseById;

public class GetCaseByIdQueryHandler(ICaseRepository caseRepository, IUserRepository userRepository, IMapper mapper)
    : IRequestHandler<GetCaseByIdQuery, Result<CaseResponseDto>>
{
    public async Task<Result<CaseResponseDto>> Handle(GetCaseByIdQuery request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.Id, ct);
        
        if (@case == null)
            throw new NotFoundException("Case", request.Id);

        // الحالة غير المنشورة متاحة للحكيم، وللباحث في نطاقه، ولصاحبها بس
        if (!CaseAccess.CanView(@case, request.ViewerId, request.ViewerRole))
            return Result<CaseResponseDto>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بالوصول لهذه الحالة.");
            
        var response = mapper.Map<CaseResponseDto>(@case);

        var creator = await userRepository.GetByIdAsync(@case.CreatedBy, ct);
        response.CreatorName = creator?.FullName ?? "مستخدم غير معروف";

        // أسماء المتبرعين: كانت بتتملي في قائمة الحالات (GetCasesQueryHandler) بس،
        // فشاشة التفاصيل كانت بتستقبل DonorName فاضي وتعرض «متبرع» لكل حد حتى لو
        // عنده اسم. بنملاها هنا بنفس الطريقة، وبنسيبها فاضية لو المستخدم نفسه
        // مش موجود (حساب محذوف) عشان الموبايل يحط الـ fallback بتاعه.
        if (response.Donations.Count != 0)
        {
            var donorIds = response.Donations.Select(d => d.DonorId).Distinct().ToList();
            var donors = await userRepository.GetByIdsAsync(donorIds, ct);
            var donorsMap = donors.ToDictionary(u => u.Id, u => u.FullName);

            foreach (var donation in response.Donations)
            {
                donation.DonorName = donorsMap.TryGetValue(donation.DonorId, out var donorName)
                    ? donorName
                    : string.Empty;
            }
        }

        // الحجب بيتحسب هنا وقت القراءة، فمفيش نسخة محجوبة محفوظة في الداتابيز.
        if (!CaseVisibility.SeesRealValues(request.ViewerRole))
            CaseVisibility.Mask(response);

        return Result<CaseResponseDto>.Success(response);
    }
}
