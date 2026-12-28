using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Admin.Commands.SaveTransferMethod;

// إنشاء أو تعديل طريقة تحويل. Id فاضي = صف جديد.
public record SaveTransferMethodCommand(
    Guid? Id,
    string Kind,
    string Number,
    string? RecipientName,
    int DisplayOrder,
    Guid? ActorId,
    string? NoteInstruction = null,
    string? PaymentLink = null) : IRequest<Result<TransferMethodDto>>;
