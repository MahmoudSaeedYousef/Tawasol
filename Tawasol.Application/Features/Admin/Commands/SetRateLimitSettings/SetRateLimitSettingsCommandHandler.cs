using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Features.Admin.Commands.AddTestExemption;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Commands.SetRateLimitSettings;

public class SetRateLimitSettingsCommandHandler(
    ISettingsService settingsService,
    IRateLimitGate gate,
    ICaseUpdateService caseUpdateService,
    ILogger<SetRateLimitSettingsCommandHandler> logger)
    : IRequestHandler<SetRateLimitSettingsCommand, Result<RateLimitSettingsDto>>
{
    public async Task<Result<RateLimitSettingsDto>> Handle(
        SetRateLimitSettingsCommand request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Result<RateLimitSettingsDto>.Failure(
                AddTestExemptionCommandHandler.Forbidden, "إعداد قواعد حد المحاولات للحكيم بس.");

        // الحفظ بنمط إعدادات المنصة: الصف نفسه فيه مين عدّل وامتى
        // (UpdatedBy/UpdatedAt)، والوصف بيقول إنه مؤقت بوضوح.
        await settingsService.SetAsync(
            AppSettingKeys.RateLimitingEnabled,
            request.Enabled,
            request.ActorId,
            ct,
            AppSettingKeys.RateLimitingEnabledDescription);

        // نسخة الذاكرة اللي حدود المعدل بتقراها تتحدّث فوراً،
        // فالقلب بيشتغل من الطلب اللي بعده على نفس السيرفر.
        await gate.RefreshAsync(ct);

        logger.LogWarning(
            "Rate limiting rules switch changed. Enabled: {Enabled}, ChangedByUserId: {UserId}, ChangedAtUtc: {ChangedAtUtc}",
            request.Enabled, request.ActorId, DateTimeOffset.UtcNow);

        await caseUpdateService.NotifyAppSettingChangedAsync(
            AppSettingKeys.RateLimitingEnabled);

        return Result<RateLimitSettingsDto>.Success(
            new RateLimitSettingsDto(request.Enabled),
            request.Enabled
                ? "قواعد حد المحاولات شغالة."
                : "قواعد حد المحاولات موقوفة مؤقتاً.");
    }
}
