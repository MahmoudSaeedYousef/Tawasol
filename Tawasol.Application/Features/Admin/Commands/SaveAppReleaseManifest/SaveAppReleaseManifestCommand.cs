using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.AppReleases;

namespace Tawasol.Application.Features.Admin.Commands.SaveAppReleaseManifest;

// إنشاء أو استبدال بيان إصدار من الحكيم، بسبب مكتوب للتدقيق.
// التوقيع اختياري هنا عشان المسودة تتحضر قبل ما محمود يولّد
// المفتاح في خطوة النشر، لكن البيان العام ما بيتنشرش من غير توقيع.
public record SaveAppReleaseManifestCommand(
    string Channel,
    string Platform,
    int SchemaVersion,
    long ManifestSeq,
    int VersionCode,
    string VersionName,
    int MinSupportedVersionCode,
    string Urgency,
    DateTime? ForceFromUtc,
    string? ForceReasonCategory,
    string DownloadUrl,
    long FileSizeBytes,
    string Sha256,
    string SigningCertSha256,
    DateTime PublishedAtUtc,
    string ReleaseNotesAr,
    string? ReleaseNotesEn,
    int RolloutPercent,
    string? MessageAr,
    string? CriticalReasonAr,
    string? SupportUrl,
    int? MinAndroidApi,
    string? Abi,
    DateTime? ExpiresAtUtc,
    string? Signature,
    string? KeyId,
    bool Paused,
    string Reason,
    Guid ActorId,
    // مصدر الحفظ لو مش الحكيم بنفسه: اعتماد خدمة CI المقيّد
    // بيحفظ بيانًا موقّعًا بس، وبيتسجل في التدقيق بمصدره المعروف.
    string? ActorSource = null) : IRequest<Result<AppReleaseManifestDto>>;
