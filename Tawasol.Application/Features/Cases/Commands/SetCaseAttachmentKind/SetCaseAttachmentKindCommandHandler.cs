using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.SetCaseAttachmentKind;

public class SetCaseAttachmentKindCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<SetCaseAttachmentKindCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(SetCaseAttachmentKindCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("الحالة مش موجودة.");

        if (!@case.SetAttachmentKind(request.AttachmentId, request.Kind))
            return Result<bool>.Failure("المرفق مش تابع للحالة دي.");

        await unitOfWork.SaveChangesAsync(ct);
        return Result<bool>.Success(true, "تم تحديث تصنيف المرفق.");
    }
}
