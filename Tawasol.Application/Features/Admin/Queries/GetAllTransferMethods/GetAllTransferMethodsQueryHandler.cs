using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Queries.GetAllTransferMethods;

public class GetAllTransferMethodsQueryHandler(ITransferMethodRepository repository)
    : IRequestHandler<GetAllTransferMethodsQuery, Result<List<TransferMethodDto>>>
{
    public async Task<Result<List<TransferMethodDto>>> Handle(GetAllTransferMethodsQuery request, CancellationToken ct)
    {
        var methods = await repository.GetAllAsync(ct);

        var result = methods
            .Select(m => new TransferMethodDto(
                m.Id, m.Kind, m.Number, m.RecipientName, m.DisplayOrder, m.IsEnabled, m.NoteInstruction, m.PaymentLink))
            .ToList();

        return Result<List<TransferMethodDto>>.Success(result, "تم جلب طرق التحويل");
    }
}
