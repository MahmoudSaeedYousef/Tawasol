namespace Tawasol.Application.DTOs.AppReleases;

// بيان إصدار كما يراه التطبيق والإدارة. SignedPayload هي الحمولة
// القانونية بالضبط اللي التوقيع اتعمل عليها (JSON بترتيب ثابت)،
// والتطبيق يتحقق من التوقيع عليها ويقرأ الحقول الموقّعة منها،
// لا من الحقول المكررة براها. Paused وEffectiveRolloutPercent
// قيود تشغيلية غير موقّعة وتقدر تقلّل العرض بس. وحقول
// Operational* وEffective* درجة إلزام تشغيلية يضبطها الحكيم من
// الإدارة بره التوقيع، والفعالة هي الأعلى بينها وبين الموقّعة
// (SignedUrgency، وهي نفس Urgency الموقّعة)؛ التطبيق يتصرف على
// الفعالة، وPaused يلغي أي إجبار فورًا مهما كانت الدرجة.
// OperationalForceReasonCategory دايمًا null دلوقتي: مفيش تصنيف
// سبب تشغيلي منفصل، وسبب رفع الدرجة المكتوب مكانه سجل التغييرات.
public record AppReleaseManifestDto(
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
    int EffectiveRolloutPercent,
    bool Paused,
    string? MessageAr,
    string? CriticalReasonAr,
    string? SupportUrl,
    int? MinAndroidApi,
    string? Abi,
    DateTime? ExpiresAtUtc,
    string? Signature,
    string? KeyId,
    bool IsSigned,
    string SignedPayload,
    string ETag,
    DateTime UpdatedAtUtc,
    Guid? UpdatedBy,
    string? OperationalUrgency,
    DateTime? OperationalForceFromUtc,
    string? OperationalForceReasonCategory,
    string SignedUrgency,
    string EffectiveUrgency,
    DateTime? EffectiveForceFromUtc);

public record AppReleaseManifestChangeLogDto(
    Guid Id,
    string Channel,
    string Platform,
    string Action,
    Guid ActorId,
    DateTime ChangedAtUtc,
    string Reason,
    string? BeforeJson,
    string AfterJson);

// انتشار نسخ العملاء مجمّعًا برقم الإصدار: عدّ فحوص وآخر ظهور،
// من غير أي معرّف مستخدم أو جهاز.
public record AppClientVersionStatDto(
    int VersionCode,
    long CheckCount,
    DateTime LastSeenAtUtc);
