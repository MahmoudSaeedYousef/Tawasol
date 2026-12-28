using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class FeedbackMessageRepository(AppDbContext context)
    : BaseRepository<FeedbackMessage>(context), IFeedbackMessageRepository
{
    // سقف أمان لرد القائمة الواحد: الأحدث الأول، والحكيم بيفرز
    // بالحالة/النوع. الرسائل اللي اتحسمت بتفضل في الجدول، فمن
    // غير سقف الرد بيكبر مع الوقت على طول.
    private const int AdminListTake = 1000;

    public async Task<List<FeedbackMessage>> GetForAdminAsync(
        FeedbackMessageStatus? status, FeedbackMessageType? type,
        CancellationToken ct = default)
    {
        var query = Context.Set<FeedbackMessage>().AsNoTracking();
        if (status.HasValue)
            query = query.Where(m => m.Status == status.Value);
        if (type.HasValue)
            query = query.Where(m => m.Type == type.Value);

        return await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(AdminListTake)
            .ToListAsync(ct);
    }

    public Task<int> CountByStatusAsync(
        FeedbackMessageStatus status, CancellationToken ct = default) =>
        Context.Set<FeedbackMessage>().CountAsync(m => m.Status == status, ct);

    public Task<int> CountByIpHashSinceAsync(
        string ipHash, DateTime sinceUtc, CancellationToken ct = default) =>
        Context.Set<FeedbackMessage>()
            .CountAsync(m => m.IpHash == ipHash && m.CreatedAt >= sinceUtc, ct);

    public async Task<DateTime?> GetIpHashCreatedAtAsync(
        string ipHash, DateTime sinceUtc, int skip, CancellationToken ct = default) =>
        await Context.Set<FeedbackMessage>()
            .Where(m => m.IpHash == ipHash && m.CreatedAt >= sinceUtc)
            .OrderBy(m => m.CreatedAt)
            .Skip(Math.Max(0, skip))
            .Select(m => (DateTime?)m.CreatedAt)
            .FirstOrDefaultAsync(ct);

    public Task<int> CountByContactPhoneSinceAsync(
        string contactPhone, DateTime sinceUtc, CancellationToken ct = default) =>
        Context.Set<FeedbackMessage>()
            .CountAsync(m => m.ContactPhone == contactPhone && m.CreatedAt >= sinceUtc, ct);

    public async Task<DateTime?> GetContactPhoneCreatedAtAsync(
        string contactPhone, DateTime sinceUtc, int skip, CancellationToken ct = default) =>
        await Context.Set<FeedbackMessage>()
            .Where(m => m.ContactPhone == contactPhone && m.CreatedAt >= sinceUtc)
            .OrderBy(m => m.CreatedAt)
            .Skip(Math.Max(0, skip))
            .Select(m => (DateTime?)m.CreatedAt)
            .FirstOrDefaultAsync(ct);
}
