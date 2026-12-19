using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

// بيان إصدار التطبيق وسجل تدقيقه وعدّ نسخ العملاء المجهول.
public interface IAppReleaseRepository
{
    Task<AppReleaseManifest?> GetAsync(
        string channel, string platform, CancellationToken ct = default);

    Task AddAsync(AppReleaseManifest manifest, CancellationToken ct = default);

    // سجل التدقيق بيتضاف في نفس الحفظ بتاع التغيير نفسه.
    Task AddChangeLogAsync(
        AppReleaseManifestChangeLog log, CancellationToken ct = default);

    Task<IReadOnlyList<AppReleaseManifestChangeLog>> GetChangeLogsAsync(
        string channel, string platform, int take, CancellationToken ct = default);

    // عدّ فحص واحد لرقم إصدار العميل في يومه، من غير أي معرّف.
    // بيحفظ بنفسه عشان الفحص العام ما يستناش حفظ تاني.
    Task RecordClientVersionCheckAsync(
        string channel, string platform, int versionCode,
        DateTime dayUtc, DateTime seenAtUtc, CancellationToken ct = default);

    Task<IReadOnlyList<AppClientVersionStat>> GetClientVersionStatsAsync(
        string channel, string platform, DateTime fromDayUtc,
        CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
