using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Users.Commands.RequestAccountDeletion;

// طلب حذف الحساب من صاحبه المسجل، موثّق بكلمة السر. الحساب يتوقف
// فوراً والحذف النهائي بعد 30 يوم.
public record RequestAccountDeletionCommand(Guid UserId, string Password)
    : IRequest<Result<AccountDeletionStatusDto>>;

public class RequestAccountDeletionCommandHandler(
    IAccountDeletionService accountDeletionService,
    TimeProvider timeProvider)
    : IRequestHandler<RequestAccountDeletionCommand, Result<AccountDeletionStatusDto>>
{
    public Task<Result<AccountDeletionStatusDto>> Handle(
        RequestAccountDeletionCommand request, CancellationToken ct) =>
        accountDeletionService.RequestAsync(
            request.UserId,
            request.Password,
            timeProvider.GetUtcNow().UtcDateTime,
            ct);
}
