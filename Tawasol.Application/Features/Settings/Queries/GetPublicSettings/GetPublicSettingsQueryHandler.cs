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
        // مفاتيح التواصل والأسماء + مفتاح استقبال البلاغات، عشان
        // مدخل «بلّغ عن حالة» يظهر ويختفي مع حالة المفتاح عند الحكيم
        var keys = AppSettingKeys.PublicContactAndIdentityKeys()
            .Append(AppSettingKeys.CaseReportsEnabled)
            .ToArray();
        var rows = await settingsService.GetByKeysAsync(keys, ct);
        var values = rows.ToDictionary(s => s.Key, s => s.Value);
        string Read(string key, string fallback) =>
            values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;

        var number = Read(AppSettingKeys.SupportWhatsAppNumber, PublicSettingsDefaults.SupportWhatsAppNumber);
        var displayFallback = number == PublicSettingsDefaults.SupportWhatsAppNumber
            ? PublicSettingsDefaults.SupportWhatsAppDisplay : number;
        var dto = new PublicSettingsDto(
            number,
            Read(AppSettingKeys.SupportWhatsAppDisplay, displayFallback),
            Read(AppSettingKeys.VillageName, PublicSettingsDefaults.VillageName),
            Read(AppSettingKeys.CommitteeName, PublicSettingsDefaults.CommitteeName),
            // الافتراضي الاستقبال شغال لو الصف لسه ما اتكتبش
            !values.TryGetValue(AppSettingKeys.CaseReportsEnabled, out var caseReports)
                || !bool.TryParse(caseReports, out var caseReportsEnabled)
                || caseReportsEnabled);

        return Result<PublicSettingsDto>.Success(dto, "تم جلب الإعدادات");
    }
}
