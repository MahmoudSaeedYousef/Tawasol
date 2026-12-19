using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class PasswordResetRequestRepository(AppDbContext context)
    : IPasswordResetRequestRepository
{
    public Task<int> CountPendingAsync(CancellationToken ct = default) =>
        context.PasswordResetRequests
            .CountAsync(r => r.Status == PasswordResetRequestStatus.Pending, ct);

    public async Task<DateTime?> OldestPendingAtAsync(CancellationToken ct = default) =>
        await context.PasswordResetRequests
            .Where(r => r.Status == PasswordResetRequestStatus.Pending)
            .OrderBy(r => r.RequestedAtUtc)
            .Select(r => (DateTime?)r.RequestedAtUtc)
            .FirstOrDefaultAsync(ct);
}
