using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Commands.SetUserActive;

public class SetUserActiveCommandHandler(
    IUserAdminService userAdminService,
    ICaseUpdateService caseUpdateService,
    ILogger<SetUserActiveCommandHandler> logger)
    : IRequestHandler<SetUserActiveCommand, Result<bool>>,
      IRequestHandler<SuspendUserCommand, Result<bool>>
{
    // تعطيل بسب: نفس المنطق، والسبب بيتحفظ على الحساب
    public Task<Result<bool>> Handle(SuspendUserCommand request, CancellationToken ct)
        => HandleCore(request.UserId, false, request.Reason, request.ActorId, ct);

    public Task<Result<bool>> Handle(SetUserActiveCommand request, CancellationToken ct)
        => HandleCore(request.UserId, request.IsActive, null, request.ActorId, ct);

    private async Task<Result<bool>> HandleCore(
        Guid userId, bool isActive, string? reason, Guid actorId, CancellationToken ct)
    {
        var result = reason is null
            ? await userAdminService.SetUserActiveAsync(userId, isActive, actorId, ct)
            : await userAdminService.SuspendUserAsync(userId, reason, actorId, ct);

        if (result.IsSuccess)
        {
            logger.LogWarning("{Action} حساب مستخدم: {UserId} بواسطة {ActorId} - السبب: {Reason}",
                isActive ? "تفعيل" : "تعطيل", userId, actorId, reason ?? "غير مذكور");
            await caseUpdateService.NotifyUserUpdatedAsync(userId,
                isActive ? "Activated" : reason is not null ? "Suspended" : "Deactivated");
        }

        return result;
    }
}
