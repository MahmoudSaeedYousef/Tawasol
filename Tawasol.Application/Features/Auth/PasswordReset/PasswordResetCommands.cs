using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Auth.PasswordReset;

// استرداد كلمة السر بطلب للحكيم (قرار محمود 2026-12-19): طلب من
// شاشة الدخول، موافقة الحكيم بتولّد رابط 30 دقيقة، والرابط
// المنتهي بيقول للمستخدم يعمل طلب جديد.
public record RequestPasswordResetCommand(string PhoneNumber)
    : IRequest<Result<bool>>;

public record ValidatePasswordResetTokenCommand(string Token)
    : IRequest<Result<PasswordResetValidateDto>>;

public record ConfirmPasswordResetCommand(string Token, string NewPassword)
    : IRequest<Result<bool>>;

public class PasswordResetCommandHandler(IRegistrationApprovalService service)
    : IRequestHandler<RequestPasswordResetCommand, Result<bool>>,
      IRequestHandler<ValidatePasswordResetTokenCommand, Result<PasswordResetValidateDto>>,
      IRequestHandler<ConfirmPasswordResetCommand, Result<bool>>
{
    public Task<Result<bool>> Handle(RequestPasswordResetCommand request, CancellationToken ct)
        => service.RequestPasswordResetAsync(request.PhoneNumber, ct);

    public Task<Result<PasswordResetValidateDto>> Handle(
        ValidatePasswordResetTokenCommand request, CancellationToken ct)
        => service.ValidatePasswordResetTokenAsync(request.Token, ct);

    public Task<Result<bool>> Handle(ConfirmPasswordResetCommand request, CancellationToken ct)
        => service.ConfirmPasswordResetAsync(request.Token, request.NewPassword, ct);
}
