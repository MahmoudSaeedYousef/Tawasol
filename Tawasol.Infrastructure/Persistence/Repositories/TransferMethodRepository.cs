using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class TransferMethodRepository(AppDbContext context) : ITransferMethodRepository
{
    public async Task<IReadOnlyList<TransferMethod>> GetAllAsync(CancellationToken ct = default)
    {
        return await context.TransferMethods
            .AsNoTracking()
            .OrderBy(m => m.DisplayOrder)
            .ThenBy(m => m.Kind)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<TransferMethod>> GetEnabledAsync(CancellationToken ct = default)
    {
        return await context.TransferMethods
            .AsNoTracking()
            .Where(m => m.IsEnabled)
            .OrderBy(m => m.DisplayOrder)
            .ThenBy(m => m.Kind)
            .ToListAsync(ct);
    }

    public Task<TransferMethod?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return context.TransferMethods.FirstOrDefaultAsync(m => m.Id == id, ct);
    }

    public async Task AddAsync(TransferMethod method, CancellationToken ct = default)
    {
        await context.TransferMethods.AddAsync(method, ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => context.SaveChangesAsync(ct);
}
