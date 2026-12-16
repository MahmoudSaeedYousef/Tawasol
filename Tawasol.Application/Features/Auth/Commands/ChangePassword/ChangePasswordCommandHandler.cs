using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Auth.Commands.ChangePassword;

public class ChangePasswordCommandHandler(IIdentityService identityService)
    : IRequestHandler<ChangePasswordCommand, Result<AuthResponseDto>>
{
    public async Task<Result<AuthResponseDto>> Handle(ChangePasswordCommand request, CancellationToken ct)
    {
        return await identityService.ChangePasswordAsync(
            request.UserId, request.CurrentPassword, request.NewPassword,
            request.RefreshToken, request.DeviceId);
    }
}
