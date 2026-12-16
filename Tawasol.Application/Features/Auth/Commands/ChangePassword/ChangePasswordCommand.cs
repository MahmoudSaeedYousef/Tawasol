using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;

namespace Tawasol.Application.Features.Auth.Commands.ChangePassword;

// تغيير كلمة السر: كلمة السر الحالية والجديدة + رمز تجديد الجهاز الحالي
// عشان تتدوّر عائلة الجلسة دي وترجع بزوج جديد، وباقي الأجهزة تتقفل.
public record ChangePasswordCommand(
    Guid UserId,
    string CurrentPassword,
    string NewPassword,
    string RefreshToken,
    string? DeviceId = null) : IRequest<Result<AuthResponseDto>>;
