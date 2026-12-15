using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class NotificationRepository(AppDbContext context) : BaseRepository<Notification>(context), INotificationRepository
{
    public async Task<IEnumerable<Notification>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await Context.Set<Notification>()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<Notification?> GetLatestUnreadByTitleAsync(
        Guid userId, string title, CancellationToken ct = default)
    {
        return await Context.Set<Notification>()
            .Where(n => n.UserId == userId && !n.IsRead && n.Title == title)
            .OrderByDescending(n => n.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<Notification>> GetDecisionContextAsync(
        Guid userId, DateTime sinceUtc, CancellationToken ct = default)
    {
        return await Context.Set<Notification>()
            .Where(n => n.UserId == userId
                && (n.CreatedAt >= sinceUtc || n.PushState == NotificationPushState.Scheduled))
            .OrderByDescending(n => n.CreatedAt)
            .Take(200)
            .ToListAsync(ct);
    }

    public async Task<int> CountExternalPushSentAsync(
        Guid userId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        // Sent بس: كل إشعار صامت أو متغطي بملخص ما بياكلش من السقف.
        return await Context.Set<Notification>()
            .CountAsync(n => n.UserId == userId
                && n.PushState == NotificationPushState.Sent
                && n.PushSentAtUtc >= fromUtc
                && n.PushSentAtUtc < toUtc, ct);
    }

    public async Task AddDeliveryAttemptAsync(
        NotificationDeliveryAttempt attempt, CancellationToken ct = default)
    {
        await Context.Set<NotificationDeliveryAttempt>().AddAsync(attempt, ct);
    }

    public async Task<List<NotificationDeliveryAttempt>> GetDeliveryAttemptsAsync(
        Guid notificationId, CancellationToken ct = default)
    {
        return await Context.Set<NotificationDeliveryAttempt>()
            .Where(a => a.NotificationId == notificationId)
            .OrderBy(a => a.AttemptNumber)
            .ToListAsync(ct);
    }

    public async Task<List<Notification>> GetDueScheduledAsync(
        DateTime nowUtc, int take, CancellationToken ct = default)
    {
        return await Context.Set<Notification>()
            .Where(n => n.PushState == NotificationPushState.Scheduled
                && n.PushScheduledForUtc != null
                && n.PushScheduledForUtc <= nowUtc)
            .OrderByDescending(n => n.Priority)
            .ThenBy(n => n.PushScheduledForUtc)
            .ThenBy(n => n.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
    }
}
