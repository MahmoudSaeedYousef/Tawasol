using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Auth.Commands.ChangePassword;

public class ChangePasswordCommandHandler(
    IIdentityService identityService,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<ChangePasswordCommand, Result<AuthResponseDto>>
{
    public async Task<Result<AuthResponseDto>> Handle(ChangePasswordCommand request, CancellationToken ct)
    {
        var result = await identityService.ChangePasswordAsync(
            request.UserId, request.CurrentPassword, request.NewPassword,
            request.RefreshToken, request.DeviceId);

        // باقي أجهزة الحساب اتقفلت جلساتها: إشارة لصاحبه بس
        if (result.IsSuccess && caseUpdateService is not null)
            await caseUpdateService.NotifyAccountSecurityChangedAsync(
                request.UserId, "PasswordChanged");

        return result;
    }
}
