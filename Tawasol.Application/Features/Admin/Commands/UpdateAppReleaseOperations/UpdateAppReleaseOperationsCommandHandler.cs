using System.Text.Json;
using MediatR;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.UpdateAppReleaseOperations;

public class UpdateAppReleaseOperationsCommandHandler(
    IAppReleaseRepository repository,
    ICaseUpdateService? caseUpdateService = null)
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

        var urgency = NormalizeUrgency(request.Urgency);
        var forceFromUtc = ToUtc(request.ForceFromUtc);
        var error = AppReleaseManifestRules.ValidateOperations(
            manifest, request.EffectiveRolloutPercent, request.Reason,
            request.ActorId, urgency, forceFromUtc);
        if (error is not null)
            return Result<AppReleaseManifestDto>.Failure(error, "تحقق من بيانات البيان");

        // قبل/بعد كاملين في سجل التغييرات، بما فيهم درجة الإلزام
        // التشغيلية والفعالة، مع الفاعل والسبب المكتوب: كل تغيير
        // درجة ليه أثر يتراجع.
        var beforeJson = JsonSerializer.Serialize(
            AppReleaseManifestMapping.ToDto(manifest));
        manifest.SetOperations(
            request.Paused, request.EffectiveRolloutPercent, request.ActorId,
            urgency, forceFromUtc);
        var dto = AppReleaseManifestMapping.ToDto(manifest);

        await repository.AddChangeLogAsync(new AppReleaseManifestChangeLog(
            manifest, AppReleaseManifestChangeActions.OperationsUpdated,
            request.ActorId, request.Reason.Trim(), beforeJson,
            JsonSerializer.Serialize(dto)), ct);
        await repository.SaveChangesAsync(ct);

        // إيقاف/فرض/تدرج: التطبيق المفتوح يعيد جلب البيان لحظيًا
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyAppReleaseChangedAsync(
                dto.Channel, dto.Platform);

        return Result<AppReleaseManifestDto>.Success(dto, "تم تحديث حالة عرض الإصدار");
    }

    private static string? NormalizeUrgency(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim().ToLowerInvariant();

    private static DateTime? ToUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
    };
}
