using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Features.Admin.Commands.AddTestExemption;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.Queries.GetRateLimitSettings;

public class GetRateLimitSettingsQueryHandler(ISettingsService settingsService)
    : IRequestHandler<GetRateLimitSettingsQuery, Result<RateLimitSettingsDto>>
{
    public async Task<Result<RateLimitSettingsDto>> Handle(
        GetRateLimitSettingsQuery request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Result<RateLimitSettingsDto>.Failure(
                AddTestExemptionCommandHandler.Forbidden, "إعداد قواعد حد المحاولات للحكيم بس.");

        // القراءة من قاعدة البيانات نفسها (مش نسخة الذاكرة) عشان
        // الحكيم يشوف الحالة الحقيقية، والافتراضي شغالة.
        var enabled = await settingsService.GetBoolAsync(
            AppSettingKeys.RateLimitingEnabled, fallback: true, ct);

        return Result<RateLimitSettingsDto>.Success(
            new RateLimitSettingsDto(enabled), "تم جلب إعداد قواعد حد المحاولات.");
    }
}
