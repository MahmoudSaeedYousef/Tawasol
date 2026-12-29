using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.SetDefaultCaseAttachment;

public class SetDefaultCaseAttachmentCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<SetDefaultCaseAttachmentCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(SetDefaultCaseAttachmentCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        try
        {
            // بيشيل الافتراضية من أي صورة تانية ويحطها على الصورة دي
            @case.SetDefaultAttachment(request.AttachmentId);
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // الرابط الجديد بيمشي للمجموعة عشان الكروت المفتوحة تبدّل صورتها
        await caseUpdateService.NotifyCaseDefaultImageChangedAsync(
            @case.Id, request.AttachmentId, @case.ResolveDefaultAttachment()?.FilePath);
        // كروت القوائم والرئيسية عند العامة تبدّل صورتها
        await caseUpdateService.NotifyCaseChangedAsync(
            @case.Id, "Attachments", CaseAccess.IsPubliclyVisible(@case));

        return Result<bool>.Success(true, "تم تعيين الصورة الافتراضية.");
    }
}
