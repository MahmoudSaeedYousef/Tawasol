using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Application.Common.Settings;

namespace Tawasol.Application.Features.Admin.Queries.GetAppSettings;

public class GetAppSettingsQueryHandler(ISettingsService settingsService)
    : IRequestHandler<GetAppSettingsQuery, Result<List<AppSettingDto>>>
{
    public async Task<Result<List<AppSettingDto>>> Handle(GetAppSettingsQuery request, CancellationToken ct)
    {
        var settings = await settingsService.GetByKeysAsync(AppSettingKeys.PublicContactAndIdentityKeys(), ct);

        var result = settings
            .Where(s => string.IsNullOrEmpty(request.Group) || s.Group == request.Group)
            .Select(s => new AppSettingDto(
                s.Key, s.Value, s.Type, s.Group, s.Description, s.UpdatedAt, s.UpdatedBy))
            .ToList();

        return Result<List<AppSettingDto>>.Success(result, "تم جلب الإعدادات");
    }
}
