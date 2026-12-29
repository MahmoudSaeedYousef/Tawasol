using System.Text.Json;
using MediatR;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.SaveAppReleaseManifest;

public class SaveAppReleaseManifestCommandHandler(
    IAppReleaseRepository repository,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<SaveAppReleaseManifestCommand, Result<AppReleaseManifestDto>>
{
    public async Task<Result<AppReleaseManifestDto>> Handle(
        SaveAppReleaseManifestCommand request, CancellationToken ct)
    {
        var data = Normalize(request);
        var error = AppReleaseManifestRules.Validate(data, request.Reason, request.ActorId);
        if (error is not null)
            return Result<AppReleaseManifestDto>.Failure(error, "تحقق من بيانات البيان");

        // اعتماد خدمة CI صلاحيته تفعيل بيان موقّع بس: لا مسودة
        // بلا توقيع، ولا إيقاف من مسار النشر — الإيقاف والتدرج
        // قرار الحكيم من الإدارة.
        var viaCiPublish = request.ActorSource == ManifestPublishToken.CiActorSource;
        if (viaCiPublish && (data.Signature is null || data.KeyId is null))
            return Result<AppReleaseManifestDto>.Failure(
                "اعتماد نشر CI بيحفظ بيانًا موقّعًا بس، بمعرّف مفتاحه.",
                "تحقق من بيانات البيان");
        if (viaCiPublish && data.Paused)
            return Result<AppReleaseManifestDto>.Failure(
                "اعتماد نشر CI ما بيوقفش بيانًا؛ الإيقاف من إدارة الحكيم.",
                "تحقق من بيانات البيان");

        var existing = await repository.GetAsync(data.Channel, data.Platform, ct);
        string? beforeJson = existing is null
            ? null
            : JsonSerializer.Serialize(AppReleaseManifestMapping.ToDto(existing));

        string action;
        AppReleaseManifest manifest;
        if (existing is null)
        {
            action = AppReleaseManifestChangeActions.Created;
            manifest = new AppReleaseManifest(data, request.ActorId);
            await repository.AddAsync(manifest, ct);
        }
        else
        {
            // الرقم التسلسلي متزايد دائمًا. الاستثناء الوحيد: توقيع
            // نفس المسودة بنفس الرقم ونفس الحمولة، عشان الحمولة اللي
            // اتوقّعت بره السيرفر هي نفسها اللي اتحضّرت هنا.
            var signingSameDraft = !existing.IsSigned
                && data.Signature is not null
                && data.ManifestSeq == existing.ManifestSeq
                && AppReleaseManifestCanonical.Build(data)
                    == AppReleaseManifestCanonical.Build(existing);
            if (data.ManifestSeq <= existing.ManifestSeq && !signingSameDraft)
            {
                return Result<AppReleaseManifestDto>.Failure(
                    "الرقم التسلسلي للبيان لازم يكون أكبر من الحالي، عشان بيان قديم ما يرجعش.",
                    "تحقق من بيانات البيان");
            }

            action = signingSameDraft
                ? AppReleaseManifestChangeActions.Signed
                : AppReleaseManifestChangeActions.Replaced;
            manifest = existing;
            manifest.Replace(data, request.ActorId);
        }

        // حفظ CI بيتسجل بفعله المميز وفاعله المعروف، فالتدقيق
        // يقول مين فعّل البيان بالضبط: الحكيم ولا أكشن النشر.
        if (viaCiPublish)
            action += "ByCiPublish";

        var dto = AppReleaseManifestMapping.ToDto(manifest);
        await repository.AddChangeLogAsync(new AppReleaseManifestChangeLog(
            manifest, action, request.ActorId, request.Reason.Trim(),
            beforeJson, JsonSerializer.Serialize(dto)), ct);
        await repository.SaveChangesAsync(ct);

        // نشر/تحديث بيان: التطبيق المفتوح يعيد جلب البيان لحظيًا
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyAppReleaseChangedAsync(
                dto.Channel, dto.Platform);

        return Result<AppReleaseManifestDto>.Success(dto, "تم حفظ بيان الإصدار");
    }

    private static AppReleaseManifestData Normalize(SaveAppReleaseManifestCommand r) => new(
        Trim(r.Channel), Trim(r.Platform), r.SchemaVersion, r.ManifestSeq,
        r.VersionCode, Trim(r.VersionName), r.MinSupportedVersionCode,
        Trim(r.Urgency), ToUtc(r.ForceFromUtc), TrimOrNull(r.ForceReasonCategory),
        Trim(r.DownloadUrl), r.FileSizeBytes,
        Trim(r.Sha256).ToLowerInvariant(),
        Trim(r.SigningCertSha256).ToLowerInvariant(),
        ToUtc(r.PublishedAtUtc), Trim(r.ReleaseNotesAr),
        TrimOrNull(r.ReleaseNotesEn), r.RolloutPercent,
        TrimOrNull(r.MessageAr), TrimOrNull(r.CriticalReasonAr),
        TrimOrNull(r.SupportUrl), r.MinAndroidApi, TrimOrNull(r.Abi),
        ToUtc(r.ExpiresAtUtc), TrimOrNull(r.Signature), TrimOrNull(r.KeyId),
        r.Paused);

    private static string Trim(string? value) => value?.Trim() ?? string.Empty;

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static DateTime? ToUtc(DateTime? value) =>
        value is null ? null : ToUtc(value.Value);
}
