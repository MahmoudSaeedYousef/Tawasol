using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.SetCaseVisibility;

public class SetCaseVisibilityCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<SetCaseVisibilityCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(SetCaseVisibilityCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // مفيش تغيير فعلي: بنرجّع نجاح من غير ما نكتب حدث.
        if (@case.HideName == request.HideName && @case.HideContact == request.HideContact)
            return Result<bool>.Success(true, "الإعدادات زي ما هي.");

        @case.SetVisibility(request.HideName, request.HideContact);

        await unitOfWork.SaveChangesAsync(ct);

        // الحجب بيتحسب وقت القراءة، فأي شاشة مفتوحة عندها النسخة القديمة.
        // الحدث ده بيخلي القوايم وشاشة التفاصيل تعيد الجلب.
        await caseUpdateService.NotifyCaseUpdatedAsync(@case.Id, @case.Title, @case.Description);
        await caseUpdateService.NotifyCaseChangedAsync(
            @case.Id, "Visibility", CaseAccess.IsPubliclyVisible(@case));

        return Result<bool>.Success(true, request.HideName || request.HideContact
            ? "تم تحديث اللي يظهر للناس."
            : "رجّعت كل البيانات تظهر للناس.");
    }
}
