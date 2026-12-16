using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Auth.Commands.Register;

public class RegisterCommandHandler(IIdentityService identityService, IPhoneVerificationService phoneVerification)
    : IRequestHandler<RegisterCommand, Result<AuthResponseDto>>
{
    public async Task<Result<AuthResponseDto>> Handle(RegisterCommand request, CancellationToken ct)
    {
        // التحقق من ملكية رقم الهاتف عبر Firebase قبل إنشاء أي حساب
        var verification = await phoneVerification.VerifyAsync(request.FirebaseIdToken, request.PhoneNumber);
        if (!verification.IsSuccess)
        {
            return Result<AuthResponseDto>.Failure(verification.Errors ?? new List<string>(), verification.Message);
        }

        // لا يوجد دور في الأمر: أي حقل role يرسله العميل يُتجاهل، والدور GeneralUser يُحدَّد في الخدمة
        // المحافظة والقرية اختياريين: مابيتفرضوش على المستخدم، وبيتحفظوا لو اتبعتوا
        return await identityService.RegisterAsync(
            request.FullName, request.PhoneNumber, request.Password,
            request.Governorate, request.Village, request.DeviceId);
    }
}
