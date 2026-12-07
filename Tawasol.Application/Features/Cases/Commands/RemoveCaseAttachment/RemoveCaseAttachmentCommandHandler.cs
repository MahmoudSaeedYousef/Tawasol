using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.RemoveCaseAttachment;

public class RemoveCaseAttachmentCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService)
    : IRequestHandler<RemoveCaseAttachmentCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RemoveCaseAttachmentCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // الملكية: الحكيم يحذف صور الحالات اللي أنشأها هو بس
        if (@case.CreatedBy != request.ActorId)
            return Result<bool>.Failure("Only the Hakim who created this case can edit it.");

        var filePath = @case.RemoveAttachment(request.AttachmentId);
        if (filePath == null)
            return Result<bool>.Failure("Attachment not found.");

        await unitOfWork.SaveChangesAsync(ct);

        // بعد نجاح الحفظ فقط: نحذف الملف من التخزين
        fileService.DeleteFile(filePath);

        return Result<bool>.Success(true, "Attachment removed successfully.");
    }
}
