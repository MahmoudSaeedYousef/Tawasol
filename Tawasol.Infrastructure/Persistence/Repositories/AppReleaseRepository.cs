using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class AppReleaseRepository(AppDbContext context) : IAppReleaseRepository
{
    public Task<AppReleaseManifest?> GetAsync(
        string channel, string platform, CancellationToken ct = default) =>
        context.AppReleaseManifests.FirstOrDefaultAsync(
            m => m.Channel == channel && m.Platform == platform, ct);

    public async Task AddAsync(AppReleaseManifest manifest, CancellationToken ct = default) =>
        await context.AppReleaseManifests.AddAsync(manifest, ct);

    public async Task AddChangeLogAsync(
        AppReleaseManifestChangeLog log, CancellationToken ct = default) =>
        await context.AppReleaseManifestChangeLogs.AddAsync(log, ct);

    public async Task<IReadOnlyList<AppReleaseManifestChangeLog>> GetChangeLogsAsync(
        string channel, string platform, int take, CancellationToken ct = default) =>
        await context.AppReleaseManifestChangeLogs
            .AsNoTracking()
            .Where(l => l.Channel == channel && l.Platform == platform)
            .OrderByDescending(l => l.ChangedAtUtc)
            .Take(take)
            .ToListAsync(ct);

    public async Task RecordClientVersionCheckAsync(
        string channel, string platform, int versionCode,
        DateTime dayUtc, DateTime seenAtUtc, CancellationToken ct = default)
    {
        var existing = await FindStatAsync(channel, platform, versionCode, dayUtc, ct);
        if (existing is not null)
        {
            existing.RecordCheck(seenAtUtc);
            await context.SaveChangesAsync(ct);
            return;
        }

        var stat = new AppClientVersionStat(channel, platform, versionCode, dayUtc, seenAtUtc);
        await context.AppClientVersionStats.AddAsync(stat, ct);
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // فحصان في نفس اللحظة لأول مرة في اليوم: الفهرس الفريد
            // كسب واحد منهم، والتاني يزوّد عدّ الصف اللي اتعمل.
            context.Entry(stat).State = EntityState.Detached;
            var winner = await FindStatAsync(channel, platform, versionCode, dayUtc, ct);
            if (winner is null)
                throw;
            winner.RecordCheck(seenAtUtc);
            await context.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<AppClientVersionStat>> GetClientVersionStatsAsync(
        string channel, string platform, DateTime fromDayUtc,
        CancellationToken ct = default) =>
        await context.AppClientVersionStats
            .AsNoTracking()
            .Where(s => s.Channel == channel && s.Platform == platform
                && s.DayUtc >= fromDayUtc)
            .ToListAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        context.SaveChangesAsync(ct);

    private Task<AppClientVersionStat?> FindStatAsync(
        string channel, string platform, int versionCode, DateTime dayUtc,
        CancellationToken ct) =>
        context.AppClientVersionStats.FirstOrDefaultAsync(
            s => s.Channel == channel && s.Platform == platform
                && s.VersionCode == versionCode && s.DayUtc == dayUtc, ct);
}
