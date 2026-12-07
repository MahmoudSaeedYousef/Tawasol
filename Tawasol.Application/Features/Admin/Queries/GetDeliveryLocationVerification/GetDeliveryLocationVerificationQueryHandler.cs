using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Queries.GetDeliveryLocationVerification;

public class GetDeliveryLocationVerificationQueryHandler(
    ISettingsService settingsService,
    IOptions<LocationVerificationOptions> locationVerificationOptions)
    : IRequestHandler<GetDeliveryLocationVerificationQuery, Result<bool>>
{
    public async Task<Result<bool>> Handle(GetDeliveryLocationVerificationQuery request, CancellationToken ct)
    {
        // لو الصف مش موجود في الداتابيز، نرجع القيمة الافتراضية من appsettings
        var enabled = await settingsService.GetBoolAsync(
            AppSettingKeys.DeliveryLocationVerificationEnabled,
            locationVerificationOptions.Value.Enabled,
            ct);

        return Result<bool>.Success(enabled, "تم جلب الإعداد");
    }
}
