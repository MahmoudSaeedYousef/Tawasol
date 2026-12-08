using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class CaseEventRepository(AppDbContext context) : ICaseEventRepository
{
    public async Task<(IReadOnlyList<CaseEvent> Events, int TotalCount)> GetTimelineAsync(
        Guid caseId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = context.CaseEvents
            .AsNoTracking()
            .Where(e => e.CaseId == caseId);

        var total = await query.CountAsync(ct);

        // الأحدث الأول، ولو في أكتر من حدث في نفس الثانية الترتيب بيفضل ثابت بالـId
        var events = await query
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (events, total);
    }
}
