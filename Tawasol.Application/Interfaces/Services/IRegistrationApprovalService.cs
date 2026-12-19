using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;

namespace Tawasol.Application.Interfaces.Services;

// موافقة الحكيم على طلبات التسجيل واسترداد كلمة السر (قرارا محمود
// 2 و12، 2026-12-19). مفيش OTP: التسجيل طلب عند الحكيم،
// والاسترداد طلب عنده وموافقته رابط 30 دقيقة استخدام واحد.
public interface IRegistrationApprovalService
{
    // طلبات التسجيل: الافتراضي المستنية قرار، وstatus يقدر يجيب
    // المرفوضة عشان الحكيم يعيد اعتمادها لو لزم.
    Task<Result<List<RegistrationRequestDto>>> ListRegistrationRequestsAsync(
        string? status, CancellationToken ct = default);

    Task<Result<RegistrationRequestDto>> ReviewRegistrationAsync(
        Guid userId, bool approve, string? reason, Guid reviewerId,
        CancellationToken ct = default);

    // طلب استرداد من شاشة الدخول: الرد عام دايمًا (نجاح بنفس
    // النص) سواء الرقم مسجل أو لأ، عشان المسار ما يكشفش وجود
    // الحساب. الطلب الفعلي بيتنشأ بس لو الحساب موجود وشغال.
    Task<Result<bool>> RequestPasswordResetAsync(
        string phoneNumber, CancellationToken ct = default);

    Task<Result<List<PasswordResetRequestDto>>> ListPasswordResetRequestsAsync(
        CancellationToken ct = default);

    Task<Result<PasswordResetApprovalDto>> ReviewPasswordResetAsync(
        Guid requestId, bool approve, string? reason, Guid reviewerId,
        CancellationToken ct = default);

    Task<Result<PasswordResetValidateDto>> ValidatePasswordResetTokenAsync(
        string token, CancellationToken ct = default);

    Task<Result<bool>> ConfirmPasswordResetAsync(
        string token, string newPassword, CancellationToken ct = default);
}
