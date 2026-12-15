using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Commands.ChangeUserRole;

public class ChangeUserRoleCommandHandler(
    IIdentityService identityService,
    ICaseUpdateService caseUpdateService,
    ILogger<ChangeUserRoleCommandHandler> logger)
    : IRequestHandler<ChangeUserRoleCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ChangeUserRoleCommand request, CancellationToken ct)
    {
        // لا يغيّر الحكيم دور نفسه: يمنع فقدان آخر حكيم بالخطأ
        if (request.UserId == request.ActorId)
            return Result<bool>.Failure("لا يمكنك تغيير دورك بنفسك.");

        var result = await identityService.ChangeRoleAsync(request.UserId, request.Role);

        if (result.IsSuccess)
        {
            logger.LogWarning("تغيير دور: المستخدم {UserId} صار {Role} بواسطة {ActorId}",
                request.UserId, request.Role, request.ActorId);
            await caseUpdateService.NotifyUserUpdatedAsync(request.UserId, "RoleChanged");
        }

        return result;
    }
}
