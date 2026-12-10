using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class PointsTransactionRepository(AppDbContext context) : IPointsTransactionRepository
{
    public async Task AddAsync(PointsTransaction transaction, CancellationToken ct = default)
    {
        await context.PointsTransactions.AddAsync(transaction, ct);
    }

    public async Task<IEnumerable<PointsTransaction>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.PointsTransactions
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(ct);
    }
}
