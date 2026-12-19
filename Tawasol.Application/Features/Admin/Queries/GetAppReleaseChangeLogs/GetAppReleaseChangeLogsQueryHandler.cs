using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Queries.GetAppReleaseChangeLogs;

public class GetAppReleaseChangeLogsQueryHandler(IAppReleaseRepository repository)
    : IRequestHandler<GetAppReleaseChangeLogsQuery, Result<List<AppReleaseManifestChangeLogDto>>>
{
    public const int MaxTake = 500;

    public async Task<Result<List<AppReleaseManifestChangeLogDto>>> Handle(
        GetAppReleaseChangeLogsQuery request, CancellationToken ct)
    {
        var take = Math.Clamp(request.Take <= 0 ? 100 : request.Take, 1, MaxTake);
        var logs = await repository.GetChangeLogsAsync(
            request.Channel?.Trim() ?? string.Empty,
            request.Platform?.Trim() ?? string.Empty, take, ct);
        var result = logs.Select(log => new AppReleaseManifestChangeLogDto(
            log.Id, log.Channel, log.Platform, log.Action, log.ActorId,
            log.ChangedAtUtc, log.Reason, log.BeforeJson, log.AfterJson)).ToList();
        return Result<List<AppReleaseManifestChangeLogDto>>.Success(
            result, "تم جلب سجل تدقيق بيان الإصدار");
    }
}
