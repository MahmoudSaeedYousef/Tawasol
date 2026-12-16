using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class TestExemptionRepository(AppDbContext context)
    : BaseRepository<TestExemption>(context), ITestExemptionRepository
{
    public async Task<List<TestExemption>> GetAllAsync(CancellationToken ct = default) =>
        await Context.Set<TestExemption>()
            .AsNoTracking()
            .OrderBy(e => e.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<TestExemption?> GetByDeviceHashAsync(
        string deviceFingerprintHash, CancellationToken ct = default) =>
        await Context.Set<TestExemption>()
            .FirstOrDefaultAsync(e => e.DeviceFingerprintHash == deviceFingerprintHash, ct);

    public async Task<TestExemption?> GetByUserIdAsync(
        Guid userId, CancellationToken ct = default) =>
        await Context.Set<TestExemption>()
            .FirstOrDefaultAsync(e => e.UserId == userId, ct);

    public void Remove(TestExemption exemption) =>
        Context.Set<TestExemption>().Remove(exemption);
}
