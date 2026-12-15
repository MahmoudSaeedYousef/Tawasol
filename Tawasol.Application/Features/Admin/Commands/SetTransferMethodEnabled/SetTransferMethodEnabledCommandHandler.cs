using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.SetTransferMethodEnabled;

public class SetTransferMethodEnabledCommandHandler(
    ITransferMethodRepository repository,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<SetTransferMethodEnabledCommand, Result<TransferMethodDto>>
{
    public async Task<Result<TransferMethodDto>> Handle(SetTransferMethodEnabledCommand request, CancellationToken ct)
    {
        var method = await repository.GetByIdAsync(request.Id, ct);
        if (method is null)
        {
            return Result<TransferMethodDto>.Failure("طريقة التحويل مش موجودة.", "مش موجود");
        }

        method.SetEnabled(request.IsEnabled, request.ActorId);
        await repository.SaveChangesAsync(ct);
        await caseUpdateService.NotifyAppSettingChangedAsync("transferMethods");

        var dto = new TransferMethodDto(
            method.Id, method.Kind, method.Number, method.RecipientName, method.DisplayOrder, method.IsEnabled,
            method.NoteInstruction);

        return Result<TransferMethodDto>.Success(
            dto, request.IsEnabled ? "تم تشغيل طريقة التحويل" : "تم إيقاف طريقة التحويل");
    }
}
