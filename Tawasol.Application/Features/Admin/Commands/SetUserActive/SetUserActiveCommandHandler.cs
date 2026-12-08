using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Commands.SetUserActive;

public class SetUserActiveCommandHandler(
    IUserAdminService userAdminService,
    ILogger<SetUserActiveCommandHandler> logger)
    : IRequestHandler<SetUserActiveCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(SetUserActiveCommand request, CancellationToken ct)
    {
        var result = await userAdminService.SetUserActiveAsync(
            request.UserId,
            request.IsActive,
            request.ActorId,
            ct);

        if (result.IsSuccess)
        {
            logger.LogWarning("{Action} حساب مستخدم: {UserId} بواسطة {ActorId}",
                request.IsActive ? "تفعيل" : "تعطيل", request.UserId, request.ActorId);
        }

        return result;
    }
}
