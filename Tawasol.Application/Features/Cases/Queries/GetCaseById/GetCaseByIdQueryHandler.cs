using AutoMapper;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Enums;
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

        // الحالة الموقوفة عن النشر مش موجودة لغير الحكيم (404 مش 403)
        if (!@case.IsPublished && !CaseAccess.IsHakim(request.ViewerRole))
            throw new NotFoundException("Case", request.Id);

        // الحالة المستنية تأكيد هوية صاحبها: بتظهر لصاحبها وللحكيم بس، والباقي 404
        if (@case.IsAwaitingIdentity
            && !CaseAccess.IsHakim(request.ViewerRole)
            && !(request.ViewerId.HasValue && @case.CreatedBy == request.ViewerId.Value))
            throw new NotFoundException("Case", request.Id);

        // الحالة غير المنشورة متاحة للحكيم، وللباحث في نطاقه، ولصاحبها بس
        if (!CaseAccess.CanView(@case, request.ViewerId, request.ViewerRole))
            return Result<CaseResponseDto>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بالوصول لهذه الحالة.");
            
        var response = mapper.Map<CaseResponseDto>(@case);
        response.IsAwaitingIdentity = @case.IsAwaitingIdentity;

        // المتعهد بيه من التبرعات المعلقة نفسها، عشان يشمل أي تبرع قديم
        response.PledgedAmount = @case.PledgedAmountFromDonations;

        // عدد المتبرعين المختلفين: شاشة التفاصيل كانت بترجعه صفر دايمًا
        // (كان بيتحسب في قايمة الحالات بس)، والزائر بيشوفه في الشكل العام
        response.DonorsCount = @case.DonorsCount;

        var creator = await userRepository.GetByIdAsync(@case.CreatedBy, ct);
        response.CreatorName = creator?.FullName ?? "مستخدم غير معروف";

        // حالة هوية صاحب الحالة: للحكيم بس، عشان يراجع الهوية الأول وبعدها يوافق
        // على الحالة أو يرفضها. بيانات مستخدم مش بيانات حالة، فمابتظهرش لحد تاني.
        if (CaseAccess.IsHakim(request.ViewerRole))
            response.CreatorIdentityStatus = creator?.IdentityStatus.ToString();

        // أسماء المتبرعين: كانت بتتملي في قائمة الحالات (GetCasesQueryHandler) بس،
        // فشاشة التفاصيل كانت بتستقبل DonorName فاضي وتعرض «متبرع» لكل حد حتى لو
        // عنده اسم. بنملاها هنا بنفس الطريقة، وبنسيبها فاضية لو المستخدم نفسه
        // مش موجود (حساب محذوف) عشان الموبايل يحط الـ fallback بتاعه.
        if (response.Donations.Count != 0)
        {
            var donorIds = response.Donations
                .Where(d => d.DonorId.HasValue)
                .Select(d => d.DonorId!.Value)
                .Distinct()
                .ToList();
            var donors = await userRepository.GetByIdsAsync(donorIds, ct);
            var donorsMap = donors.ToDictionary(u => u.Id, u => u.FullName);

            foreach (var donation in response.Donations)
            {
                // تبرع الضيف مالوش حساب ولا اسم
                var donorName = donation.DonorId.HasValue
                    && donorsMap.TryGetValue(donation.DonorId.Value, out var name)
                        ? name
                        : string.Empty;

                // الاسم الحقيقي للحكيم ولصاحب التبرع، والنص البديل لأي حد تاني
                donation.DonorName = DonorVisibility.ResolveName(
                    donation.IsAnonymous,
                    donorName,
                    donation.Type == DonationType.InKind,
                    donation.DonorId,
                    request.ViewerId,
                    request.ViewerRole);
            }
        }

        // الإيصال للحكيم بس، في أي مكان بيتعرض فيه التبرع
        CaseVisibility.HideReceipts(response, request.ViewerRole);

        // الحجب بيتحسب هنا وقت القراءة حسب المشاهد والحالة: التقارير
        // والبيانات الحساسة للحكيم وصاحب الحالة والباحث المسؤول بس.
        CaseVisibility.Apply(response, @case, request.ViewerId, request.ViewerRole);

        return Result<CaseResponseDto>.Success(response);
    }
}
