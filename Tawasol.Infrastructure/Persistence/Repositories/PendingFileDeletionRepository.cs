using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class PendingFileDeletionRepository(AppDbContext context) : IPendingFileDeletionRepository
{
    public async Task AddRangeAsync(IEnumerable<PendingFileDeletion> items, CancellationToken ct = default)
    {
        await context.PendingFileDeletions.AddRangeAsync(items, ct);
    }

    public async Task<List<PendingFileDeletion>> GetBatchAsync(int batchSize, Guid? caseId = null, CancellationToken ct = default)
    {
        var query = context.PendingFileDeletions.AsQueryable();

        if (caseId.HasValue)
            query = query.Where(x => x.CaseId == caseId.Value);

        return await query
            .OrderBy(x => x.CreatedAt)
            .Take(batchSize)
            .ToListAsync(ct);
    }

    public void RemoveRange(IEnumerable<PendingFileDeletion> items)
    {
        context.PendingFileDeletions.RemoveRange(items);
    }

    public Task<int> CountAsync(CancellationToken ct = default)
    {
        return context.PendingFileDeletions.CountAsync(ct);
    }
}
