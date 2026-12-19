using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Queries.GetAppClientVersionStats;

public class GetAppClientVersionStatsQueryHandler(IAppReleaseRepository repository)
    : IRequestHandler<GetAppClientVersionStatsQuery, Result<List<AppClientVersionStatDto>>>
{
    public async Task<Result<List<AppClientVersionStatDto>>> Handle(
        GetAppClientVersionStatsQuery request, CancellationToken ct)
    {
        var days = Math.Clamp(request.Days <= 0 ? 30 : request.Days, 1, 365);
        var fromDay = DateTime.UtcNow.Date.AddDays(-(days - 1));
        var rows = await repository.GetClientVersionStatsAsync(
            request.Channel?.Trim() ?? string.Empty,
            request.Platform?.Trim() ?? string.Empty, fromDay, ct);
        var result = rows
            .GroupBy(r => r.VersionCode)
            .Select(g => new AppClientVersionStatDto(
                g.Key, g.Sum(r => r.CheckCount), g.Max(r => r.LastSeenAtUtc)))
            .OrderByDescending(s => s.VersionCode)
            .ToList();
        return Result<List<AppClientVersionStatDto>>.Success(
            result, "تم جلب انتشار نسخ التطبيق");
    }
}
