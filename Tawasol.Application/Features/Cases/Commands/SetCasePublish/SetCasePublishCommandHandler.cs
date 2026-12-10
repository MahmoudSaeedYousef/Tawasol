using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.SetCasePublish;

public class SetCasePublishCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<SetCasePublishCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(SetCasePublishCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // مفيش تغيير فعلي: بنرجّع نجاح من غير ما نكتب حدث في السجل.
        if (@case.IsPublished == request.IsPublished)
            return Result<bool>.Success(true,
                request.IsPublished ? "الحالة ظاهرة للناس بالفعل." : "الحالة موقوفة عن النشر بالفعل.");

        // الإيقاف مسموح لحالة منشورة بس، والشرط ده في الـ Domain ويرمي DomainException (400).
        // الحدث بيتسجل لوحده من الـ CaseEventInterceptor.
        @case.SetPublishState(request.IsPublished);

        await unitOfWork.SaveChangesAsync(ct);

        // الحالة اختفت من القوايم أو رجعت لها، فالشاشات المفتوحة تعيد الجلب.
        await caseUpdateService.NotifyCaseUpdatedAsync(@case.Id, @case.Title, @case.Description);

        return Result<bool>.Success(true,
            request.IsPublished ? "تمت إعادة نشر الحالة." : "تم إيقاف نشر الحالة.");
    }
}
