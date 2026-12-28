using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Settings.Queries.GetTransferMethods;

public class GetTransferMethodsQueryHandler(ITransferMethodRepository repository)
    : IRequestHandler<GetTransferMethodsQuery, Result<List<TransferMethodDto>>>
{
    public async Task<Result<List<TransferMethodDto>>> Handle(GetTransferMethodsQuery request, CancellationToken ct)
    {
        var methods = await repository.GetEnabledAsync(ct);

        var result = methods
            .Select(m => new TransferMethodDto(
                m.Id, m.Kind, m.Number, m.RecipientName, m.DisplayOrder, m.IsEnabled, m.NoteInstruction, m.PaymentLink))
            .ToList();

        // قايمة فاضية مش خطأ: معناها كل الطرق مقفولة، والتطبيق بيخفي بلوك التحويل.
        return Result<List<TransferMethodDto>>.Success(result, "تم جلب طرق التحويل");
    }
}
