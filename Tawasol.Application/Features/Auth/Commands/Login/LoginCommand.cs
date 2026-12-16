using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;

namespace Tawasol.Application.Features.Auth.Commands.Login;

// deviceId اختياري: معرّف جهاز بيولّده التطبيق مرة واحدة، بيتبعت مع
// الدخول عشان الجلسة تتربط بجهازها (هاش بس بيتحفظ). العميل القديم
// اللي ما بيبعتوش بيدخل عادي.
public record LoginCommand(
    string PhoneNumber,
    string Password,
    string? DeviceId = null) : IRequest<Result<AuthResponseDto>>;
