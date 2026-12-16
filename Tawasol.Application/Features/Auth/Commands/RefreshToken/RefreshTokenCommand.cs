using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;

namespace Tawasol.Application.Features.Auth.Commands.RefreshToken;

// expiredToken اختياري: صاحب الجلسة بيتعرف من صف رمز التجديد نفسه،
// والحقل القديم بيتقبل وبيتحقق من تطابق صاحبه بس (توافق خلفي).
public record RefreshTokenCommand(
    string RefreshToken,
    string? ExpiredToken = null,
    string? DeviceId = null) : IRequest<Result<AuthResponseDto>>;
