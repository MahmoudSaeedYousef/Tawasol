using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;

namespace Tawasol.Application.Features.Auth.Commands.Register;

public record RegisterCommand(
    string FullName,
    string PhoneNumber,
    string Password,
    // مهمل: مفيش OTP من قرار 2026-12-19، والحقل باقي للتوافق بس
    string? FirebaseIdToken = null,
    // القرية إلزامية في التسجيل الجديد وبتتحفظ فعلًا؛ غياب الحقل
    // من عميل قديم مقبول مؤقتًا (شوف الـhandler)
    string? Governorate = null,
    string? Village = null,
    // معرّف جهاز اختياري بيولّده التطبيق: بيتربط بالجلسة (هاش بس)
    string? DeviceId = null) : IRequest<Result<AuthResponseDto>>;
