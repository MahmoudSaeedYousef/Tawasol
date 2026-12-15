using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Commands.UpdateUser;

public class UpdateUserCommandHandler(
    IUserAdminService userAdminService,
    ICaseUpdateService caseUpdateService,
    ILogger<UpdateUserCommandHandler> logger)
    : IRequestHandler<UpdateUserCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(UpdateUserCommand request, CancellationToken ct)
    {
        var result = await userAdminService.UpdateUserAsync(
            request.UserId,
            request.FullName,
            request.PhoneNumber,
            request.Role,
            request.ActorId,
            ct);

        if (result.IsSuccess)
        {
            logger.LogWarning("تعديل بيانات مستخدم: {UserId} بواسطة {ActorId}",
                request.UserId, request.ActorId);
            await caseUpdateService.NotifyUserUpdatedAsync(request.UserId, "Updated");
        }

        return result;
    }
}
