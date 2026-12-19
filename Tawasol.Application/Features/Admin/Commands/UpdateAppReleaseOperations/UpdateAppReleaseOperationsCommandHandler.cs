using System.Text.Json;
using MediatR;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.UpdateAppReleaseOperations;

public class UpdateAppReleaseOperationsCommandHandler(IAppReleaseRepository repository)
    : IRequestHandler<UpdateAppReleaseOperationsCommand, Result<AppReleaseManifestDto>>
{
    public async Task<Result<AppReleaseManifestDto>> Handle(
        UpdateAppReleaseOperationsCommand request, CancellationToken ct)
    {
        var manifest = await repository.GetAsync(
            request.Channel?.Trim() ?? string.Empty,
            request.Platform?.Trim() ?? string.Empty, ct);
        if (manifest is null)
        {
            return Result<AppReleaseManifestDto>.Failure(
                "بيان الإصدار مش موجود للقناة والمنصة دول.", "مش موجود");
        }

        var error = AppReleaseManifestRules.ValidateOperations(
            manifest, request.EffectiveRolloutPercent, request.Reason, request.ActorId);
        if (error is not null)
            return Result<AppReleaseManifestDto>.Failure(error, "تحقق من بيانات البيان");

        var beforeJson = JsonSerializer.Serialize(
            AppReleaseManifestMapping.ToDto(manifest));
        manifest.SetOperations(
            request.Paused, request.EffectiveRolloutPercent, request.ActorId);
        var dto = AppReleaseManifestMapping.ToDto(manifest);

        await repository.AddChangeLogAsync(new AppReleaseManifestChangeLog(
            manifest, AppReleaseManifestChangeActions.OperationsUpdated,
            request.ActorId, request.Reason.Trim(), beforeJson,
            JsonSerializer.Serialize(dto)), ct);
        await repository.SaveChangesAsync(ct);

        return Result<AppReleaseManifestDto>.Success(dto, "تم تحديث حالة عرض الإصدار");
    }
}
