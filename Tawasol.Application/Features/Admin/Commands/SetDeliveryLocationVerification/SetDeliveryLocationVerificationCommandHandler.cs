using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Commands.SetDeliveryLocationVerification;

public class SetDeliveryLocationVerificationCommandHandler(
    ISettingsService settingsService,
    ICaseUpdateService caseUpdateService,
    ILogger<SetDeliveryLocationVerificationCommandHandler> logger)
    : IRequestHandler<SetDeliveryLocationVerificationCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(SetDeliveryLocationVerificationCommand request, CancellationToken ct)
    {
        await settingsService.SetAsync(
            AppSettingKeys.DeliveryLocationVerificationEnabled,
            request.Enabled,
            request.ActorId,
            ct);

        // أثر التغيير: مين قفل/فتح الفحص وامتى (الصف نفسه فيه UpdatedBy و UpdatedAt كمان)
        logger.LogWarning(
            "Delivery location verification setting changed. Enabled: {Enabled}, ChangedByUserId: {UserId}, ChangedAtUtc: {ChangedAtUtc}",
            request.Enabled, request.ActorId, DateTimeOffset.UtcNow);

        await caseUpdateService.NotifyAppSettingChangedAsync(
            AppSettingKeys.DeliveryLocationVerificationEnabled);

        return Result<bool>.Success(request.Enabled, "تم تحديث الإعداد");
    }
}
