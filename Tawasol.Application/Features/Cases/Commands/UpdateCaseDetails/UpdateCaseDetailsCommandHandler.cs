using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.UpdateCaseDetails;

public class UpdateCaseDetailsCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<UpdateCaseDetailsCommand, Result<bool>>
{
    // كود خطأ ثابت لطلب مفيهوش أي حقل يتعدل
    public const string NothingToUpdate = "NOTHING_TO_UPDATE";

    public async Task<Result<bool>> Handle(UpdateCaseDetailsCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null) return Result<bool>.Failure("Case not found.");

        if (request.Title is null && request.Description is null)
            return Result<bool>.Failure(NothingToUpdate, "مفيش حاجة تتعدل: ابعت عنوان أو وصف.");

        try
        {
            // كل حقل بيتعدل بس لو اتبعت: تعديل الوصف لوحده مايلمسش العنوان،
            // وتعديل العنوان لوحده مايلمسش الوصف (نفس سلوك الموبايل الحالي).
            if (request.Title is not null)
                @case.UpdateTitle(request.Title);

            if (request.Description is not null)
                @case.UpdateDescription(request.Description);
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseUpdatedAsync(@case.Id, @case.Title, @case.Description);
        // القوائم والرئيسية وشاشة الزائر: إشارة إعادة جلب، والعامة
        // بس لو الحالة ظاهرة ليهم أصلًا
        await caseUpdateService.NotifyCaseChangedAsync(
            @case.Id, "Details", CaseAccess.IsPubliclyVisible(@case));

        return Result<bool>.Success(true, "Case updated successfully.");
    }
}
