using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.ReorderCaseAttachments;

public class ReorderCaseAttachmentsCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<ReorderCaseAttachmentsCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ReorderCaseAttachmentsCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        try
        {
            // الترتيب بيتحفظ كأرقام متسلسلة على الصور نفسها، فكل الردود بترجع بيه
            @case.ReorderAttachments(request.AttachmentIds);
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // الترتيب الجديد بيمشي للمجموعة عشان أي شاشة مفتوحة تعيد الترتيب فوراً
        await caseUpdateService.NotifyCaseAttachmentsReorderedAsync(@case.Id, request.AttachmentIds);
        await caseUpdateService.NotifyCaseChangedAsync(
            @case.Id, "Attachments", CaseAccess.IsPubliclyVisible(@case));

        return Result<bool>.Success(true, "تم ترتيب الصور.");
    }
}
