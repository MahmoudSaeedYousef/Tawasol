using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Auth.Commands.Logout;

public class LogoutCommandHandler(IIdentityService identityService)
    : IRequestHandler<LogoutCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(LogoutCommand request, CancellationToken ct)
    {
        return await identityService.LogoutAsync(
            request.UserId, request.RefreshToken, request.DeviceToken, request.DeviceId);
    }
}
