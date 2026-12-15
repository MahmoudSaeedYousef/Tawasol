using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Users.Commands.CancelAccountDeletion;

// إلغاء طلب حذف الحساب قبل التنفيذ. متاح أثناء فترة السماح بعد دخول
// موثّق بكلمة السر، والدخول ده مقيّد لمسار الحذف بس لحد الإلغاء.
public record CancelAccountDeletionCommand(Guid UserId)
    : IRequest<Result<AccountDeletionCancelledDto>>;

public class CancelAccountDeletionCommandHandler(
    IAccountDeletionService accountDeletionService,
    TimeProvider timeProvider)
    : IRequestHandler<CancelAccountDeletionCommand, Result<AccountDeletionCancelledDto>>
{
    public Task<Result<AccountDeletionCancelledDto>> Handle(
        CancelAccountDeletionCommand request, CancellationToken ct) =>
        accountDeletionService.CancelAsync(
            request.UserId,
            timeProvider.GetUtcNow().UtcDateTime,
            ct);
}
