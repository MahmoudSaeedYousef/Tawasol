using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.RemoveCaseAttachment;

public class RemoveCaseAttachmentCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<RemoveCaseAttachmentCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RemoveCaseAttachmentCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        var filePaths = @case.RemoveAttachment(request.AttachmentId);
        if (filePaths == null)
            return Result<bool>.Failure("Attachment not found.");

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseAttachmentRemovedAsync(@case.Id, request.AttachmentId);
        await caseUpdateService.NotifyCaseChangedAsync(
            @case.Id, "Attachments", CaseAccess.IsPubliclyVisible(@case));

        // بعد نجاح الحفظ فقط: نحذف الملف من التخزين — الصورة نفسها والأصل قبل الطمس لو موجود
        foreach (var filePath in filePaths)
            fileService.DeleteFile(filePath);

        return Result<bool>.Success(true, "Attachment removed successfully.");
    }
}
