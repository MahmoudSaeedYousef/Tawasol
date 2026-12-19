using MediatR;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Queries.GetAdminAppReleaseManifest;

public class GetAdminAppReleaseManifestQueryHandler(IAppReleaseRepository repository)
    : IRequestHandler<GetAdminAppReleaseManifestQuery, Result<AppReleaseManifestDto>>
{
    public async Task<Result<AppReleaseManifestDto>> Handle(
        GetAdminAppReleaseManifestQuery request, CancellationToken ct)
    {
        var manifest = await repository.GetAsync(
            request.Channel?.Trim() ?? string.Empty,
            request.Platform?.Trim() ?? string.Empty, ct);
        if (manifest is null)
        {
            return Result<AppReleaseManifestDto>.Failure(
                "بيان الإصدار مش موجود للقناة والمنصة دول.", "مش موجود");
        }
        return Result<AppReleaseManifestDto>.Success(
            AppReleaseManifestMapping.ToDto(manifest), "تم جلب بيان الإصدار");
    }
}
