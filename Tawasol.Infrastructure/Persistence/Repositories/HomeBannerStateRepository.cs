using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class HomeBannerStateRepository(AppDbContext context)
    : BaseRepository<HomeBannerState>(context), IHomeBannerStateRepository
{
    public async Task<List<HomeBannerState>> GetByUserIdAsync(
        Guid userId, CancellationToken ct = default)
    {
        return await Context.Set<HomeBannerState>()
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.UpdatedAtUtc)
            .ToListAsync(ct);
    }

    public void Remove(HomeBannerState state) => Context.Set<HomeBannerState>().Remove(state);
}
