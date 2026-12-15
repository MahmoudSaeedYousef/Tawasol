using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class DonationHoldRepository(AppDbContext context) : IDonationHoldRepository
{
    public async Task AddAsync(DonationHold hold, CancellationToken ct = default) =>
        await context.DonationHolds.AddAsync(hold, ct);

    public Task<DonationHold?> GetByIdAsync(Guid holdId, CancellationToken ct = default) =>
        context.DonationHolds.FirstOrDefaultAsync(h => h.Id == holdId, ct);

    public Task<DonationHold?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) =>
        context.DonationHolds.AsNoTracking().FirstOrDefaultAsync(h => h.IdempotencyKey == key, ct);

    // متتبعة قصداً: اللي بينادي بيعلّم المنتهي وبيعدّل/يلغي/يحوّل
    // وبيحفظ في نفس الترانزاكشن اللي قافلة صف الحالة.
    public Task<List<DonationHold>> ListActiveByCaseAsync(Guid caseId, CancellationToken ct = default) =>
        context.DonationHolds
            .Where(h => h.CaseId == caseId && h.Status == DonationHoldStatus.Active)
            .OrderBy(h => h.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<List<Guid>> ListCaseIdsWithExpiredActiveHoldsAsync(
        DateTime nowUtc, int take, CancellationToken ct = default) =>
        await context.DonationHolds.AsNoTracking()
            .Where(h => h.Status == DonationHoldStatus.Active && h.ExpiresAtUtc <= nowUtc)
            .Select(h => h.CaseId)
            .Distinct()
            .Take(Math.Max(1, take))
            .ToListAsync(ct);
}
