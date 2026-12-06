using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Auth.Commands.Register;

public class RegisterCommandHandler(IIdentityService identityService)
    : IRequestHandler<RegisterCommand, Result<AuthResponseDto>>
{
    public async Task<Result<AuthResponseDto>> Handle(RegisterCommand request, CancellationToken ct)
    {
        // request.Role ما زال موجوداً في الأمر للتوافق مع التطبيق، لكنه لا يُستخدم:
        // الدور يُحدَّد في الخدمة (GeneralUser) حتى لا يصبح أحد حكيماً من العميل
        return await identityService.RegisterAsync(request.FullName, request.PhoneNumber, request.Password);
    }
}
