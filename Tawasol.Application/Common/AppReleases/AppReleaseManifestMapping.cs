using Tawasol.Application.DTOs.AppReleases;
using Tawasol.Domain.Entities;

namespace Tawasol.Application.Common.AppReleases;

public static class AppReleaseManifestMapping
{
    public static AppReleaseManifestDto ToDto(AppReleaseManifest manifest) => new(
        manifest.Channel,
        manifest.Platform,
        manifest.SchemaVersion,
        manifest.ManifestSeq,
        manifest.VersionCode,
        manifest.VersionName,
        manifest.MinSupportedVersionCode,
        manifest.Urgency,
        manifest.ForceFromUtc,
        manifest.ForceReasonCategory,
        manifest.DownloadUrl,
        manifest.FileSizeBytes,
        manifest.Sha256,
        manifest.SigningCertSha256,
        manifest.PublishedAtUtc,
        manifest.ReleaseNotesAr,
        manifest.ReleaseNotesEn,
        manifest.RolloutPercent,
        manifest.EffectiveRollout,
        manifest.Paused,
        manifest.MessageAr,
        manifest.CriticalReasonAr,
        manifest.SupportUrl,
        manifest.MinAndroidApi,
        manifest.Abi,
        manifest.ExpiresAtUtc,
        manifest.Signature,
        manifest.KeyId,
        manifest.IsSigned,
        AppReleaseManifestCanonical.Build(manifest),
        AppReleaseManifestCanonical.ComputeETag(manifest),
        manifest.UpdatedAtUtc,
        manifest.UpdatedBy,
        manifest.OperationalUrgency,
        manifest.OperationalForceFromUtc,
        // مفيش تصنيف سبب تشغيلي منفصل؛ سبب الحكيم المكتوب في
        // سجل التغييرات، وتصنيف الموقّعة هو ForceReasonCategory.
        OperationalForceReasonCategory: null,
        manifest.Urgency,
        manifest.EffectiveUrgency,
        manifest.EffectiveForceFromUtc);
}
