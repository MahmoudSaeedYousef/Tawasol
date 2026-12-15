using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class DonationQueueRepository(AppDbContext context) : IDonationQueueRepository
{
    public async Task AddAsync(DonationQueueEntry entry, CancellationToken ct = default) =>
        await context.DonationQueueEntries.AddAsync(entry, ct);

    public Task<DonationQueueEntry?> GetByIdAsync(Guid entryId, CancellationToken ct = default) =>
        context.DonationQueueEntries.FirstOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<DonationQueueEntry?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) =>
        context.DonationQueueEntries.AsNoTracking().FirstOrDefaultAsync(e => e.IdempotencyKey == key, ct);

    public Task<List<DonationQueueEntry>> ListLiveByCaseAsync(Guid caseId, CancellationToken ct = default) =>
        context.DonationQueueEntries
            .Where(e => e.CaseId == caseId
                && (e.Status == DonationQueueEntryStatus.Waiting
                    || e.Status == DonationQueueEntryStatus.Active))
            .OrderBy(e => e.JoinedAtUtc)
            .ToListAsync(ct);

    public Task<DonationQueueEntry?> GetLatestByOwnerAsync(Guid caseId, string ownerKey, CancellationToken ct = default) =>
        context.DonationQueueEntries.AsNoTracking()
            .Where(e => e.CaseId == caseId && e.OwnerKey == ownerKey)
            .OrderByDescending(e => e.JoinedAtUtc)
            .ThenByDescending(e => e.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<List<Guid>> ListCaseIdsWithLiveEntriesAsync(int take, CancellationToken ct = default) =>
        await context.DonationQueueEntries.AsNoTracking()
            .Where(e => e.Status == DonationQueueEntryStatus.Waiting
                || e.Status == DonationQueueEntryStatus.Active)
            .Select(e => e.CaseId).Distinct().Take(Math.Max(1, take)).ToListAsync(ct);

    public async Task<List<Guid>> GetAudienceDonorIdsAsync(Guid caseId, CancellationToken ct = default) =>
        await context.DonationQueueEntries.AsNoTracking()
            .Where(e => e.CaseId == caseId && e.DonorId.HasValue)
            .Select(e => e.DonorId!.Value).Distinct().ToListAsync(ct);
}
