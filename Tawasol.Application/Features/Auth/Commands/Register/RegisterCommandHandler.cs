using MediatR;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Auth.Commands.Register;

// مفيش OTP خالص (قرار محمود 2026-12-19): التسجيل مباشر وبيفتح
// طلب تسجيل عند الحكيم يوافق أو يرفض بسبب مكتوب. حقل
// FirebaseIdToken لسه في العقد عشان العملاء القدامى ما يتكسروش،
// وبيتتجاهل تمامًا.
public class RegisterCommandHandler(
    IIdentityService identityService,
    IConfiguration? configuration = null)
    : IRequestHandler<RegisterCommand, Result<AuthResponseDto>>
{
    public const string VillageRequired = "VILLAGE_REQUIRED";

    public async Task<Result<AuthResponseDto>> Handle(RegisterCommand request, CancellationToken ct)
    {
        // القرية إلزامية وبتتحفظ فعلًا (قرار 13). التوافق المؤقت:
        // عميل قديم ما بيبعتش الحقل أصلًا (null) لسه بيعدي لحد ما
        // النسخ القديمة تخرج، وده بيتقفل بإعداد
        // Registration:RequireVillage=true. حقل مبعوت فاضي بيترفض
        // دايمًا لأنه عميل جديد ناقص بيانات.
        var requireVillage = configuration?.GetValue<bool>("Registration:RequireVillage") ?? false;
        if (string.IsNullOrWhiteSpace(request.Village)
            && (requireVillage || request.Village is not null))
        {
            return Result<AuthResponseDto>.Failure(
                VillageRequired, "القرية مطلوبة في التسجيل.");
        }

        // لا يوجد دور في الأمر: أي حقل role يرسله العميل يُتجاهل، والدور GeneralUser يُحدَّد في الخدمة
        return await identityService.RegisterAsync(
            request.FullName, request.PhoneNumber, request.Password,
            request.Governorate, request.Village, request.DeviceId);
    }
}
