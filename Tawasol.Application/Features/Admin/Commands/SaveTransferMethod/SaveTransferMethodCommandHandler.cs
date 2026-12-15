using System.Linq;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Domain.Entities;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.SaveTransferMethod;

public class SaveTransferMethodCommandHandler(
    ITransferMethodRepository repository,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<SaveTransferMethodCommand, Result<TransferMethodDto>>
{
    public async Task<Result<TransferMethodDto>> Handle(SaveTransferMethodCommand request, CancellationToken ct)
    {
        var kind = (request.Kind ?? string.Empty).Trim();
        if (!TransferMethodKinds.IsKnown(kind))
        {
            return Result<TransferMethodDto>.Failure(
                "نوع طريقة التحويل مش معروف. المسموح: VodafoneCash أو InstaPay أو Wallet.",
                "تحقق من البيانات");
        }

        // الرقم بيتعرض للمتبرع زي ما هو، فبنقبل أرقام بس (ومعاها + أو - أو مسافة)
        var number = (request.Number ?? string.Empty).Trim();
        if (number.Length < 6 || number.Length > 32)
        {
            return Result<TransferMethodDto>.Failure(
                "رقم التحويل لازم يكون من 6 لـ32 خانة.",
                "تحقق من البيانات");
        }

        if (number.Any(c => !char.IsDigit(c) && c != '+' && c != '-' && c != ' '))
        {
            return Result<TransferMethodDto>.Failure(
                "رقم التحويل بيتقبل أرقام بس (وممكن + أو - أو مسافة).",
                "تحقق من البيانات");
        }

        TransferMethod method;

        if (request.Id is { } id && id != Guid.Empty)
        {
            var existing = await repository.GetByIdAsync(id, ct);
            if (existing is null)
            {
                return Result<TransferMethodDto>.Failure(
                    "طريقة التحويل مش موجودة.",
                    "مش موجود");
            }

            existing.Update(kind, number, request.RecipientName, request.DisplayOrder, request.ActorId);
            method = existing;
        }
        else
        {
            method = new TransferMethod(kind, number, request.RecipientName, request.DisplayOrder, request.ActorId);
            await repository.AddAsync(method, ct);
        }

        await repository.SaveChangesAsync(ct);
        await caseUpdateService.NotifyAppSettingChangedAsync("transferMethods");

        var dto = new TransferMethodDto(
            method.Id, method.Kind, method.Number, method.RecipientName, method.DisplayOrder, method.IsEnabled);

        return Result<TransferMethodDto>.Success(dto, "تم حفظ طريقة التحويل");
    }
}
