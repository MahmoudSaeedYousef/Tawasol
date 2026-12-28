using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Settings.Queries.GetPublicSettings;

public class GetPublicSettingsQueryHandler(ISettingsService settingsService)
    : IRequestHandler<GetPublicSettingsQuery, Result<PublicSettingsDto>>
{
    public async Task<Result<PublicSettingsDto>> Handle(GetPublicSettingsQuery request, CancellationToken ct)
    {
        var rows = await settingsService.GetByKeysAsync(AppSettingKeys.PublicSettingsKeys(), ct);
        var values = rows.ToDictionary(s => s.Key, s => s.Value);
        string Read(string key, string fallback) =>
            values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;

        var number = Read(AppSettingKeys.SupportWhatsAppNumber, PublicSettingsDefaults.SupportWhatsAppNumber);
        var displayFallback = number == PublicSettingsDefaults.SupportWhatsAppNumber
            ? PublicSettingsDefaults.SupportWhatsAppDisplay : number;
        // استقبال الشكاوى والاقتراحات مفتوح افتراضياً، وبيتقفل
        // بس لو الحكيم كتب false صراحة في المفتاح
        var feedbackEnabled = !values.TryGetValue(AppSettingKeys.FeedbackEnabled, out var feedbackValue)
            || !bool.TryParse(feedbackValue, out var parsedFeedback)
            || parsedFeedback;
        var dto = new PublicSettingsDto(
            number,
            Read(AppSettingKeys.SupportWhatsAppDisplay, displayFallback),
            Read(AppSettingKeys.VillageName, PublicSettingsDefaults.VillageName),
            Read(AppSettingKeys.CommitteeName, PublicSettingsDefaults.CommitteeName),
            feedbackEnabled);

        return Result<PublicSettingsDto>.Success(dto, "تم جلب الإعدادات");
    }
}
