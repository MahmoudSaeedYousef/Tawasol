using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;

namespace Tawasol.Application.Features.Auth.Commands.Register;

public record RegisterCommand(
    string FullName,
    string PhoneNumber,
    string Password,
    string? FirebaseIdToken = null,
    // مكان المستخدم (اختياري تماماً): التسجيل القديم من غير الحقلين شغال زي ما هو
    string? Governorate = null,
    string? Village = null,
    // معرّف جهاز اختياري بيولّده التطبيق: بيتربط بالجلسة (هاش بس)
    string? DeviceId = null) : IRequest<Result<AuthResponseDto>>;
