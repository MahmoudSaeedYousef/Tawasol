using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Queries.GetTransferMethodChangeLogs;

public class GetTransferMethodChangeLogsQueryHandler(ITransferMethodRepository repository)
    : IRequestHandler<GetTransferMethodChangeLogsQuery, Result<List<TransferMethodChangeLogDto>>>
{
    public const int MaxTake = 500;

    public async Task<Result<List<TransferMethodChangeLogDto>>> Handle(
        GetTransferMethodChangeLogsQuery request, CancellationToken ct)
    {
        var take = Math.Clamp(request.Take <= 0 ? 100 : request.Take, 1, MaxTake);
        var logs = await repository.GetChangeLogsAsync(take, ct);

        var result = logs.Select(log => new TransferMethodChangeLogDto(
            log.Id,
            log.TransferMethodId,
            log.Action,
            log.ActorId,
            log.ChangedAt,
            log.OldKind is null
                ? null
                : new TransferMethodStateDto(
                    log.OldKind, log.OldNumber ?? string.Empty, log.OldRecipientName,
                    log.OldNoteInstruction, log.OldIsEnabled ?? false, log.OldDisplayOrder ?? 0,
                    log.OldPaymentLink),
            new TransferMethodStateDto(
                log.NewKind, log.NewNumber, log.NewRecipientName,
                log.NewNoteInstruction, log.NewIsEnabled, log.NewDisplayOrder,
                log.NewPaymentLink))).ToList();

        return Result<List<TransferMethodChangeLogDto>>.Success(result, "تم جلب سجل تغييرات طرق التحويل");
    }
}
