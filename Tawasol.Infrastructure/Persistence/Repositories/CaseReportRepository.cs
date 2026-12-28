using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class CaseReportRepository(AppDbContext context) : ICaseReportRepository
{
    public async Task AddAsync(CaseReport report, CancellationToken ct = default) =>
        await context.CaseReports.AddAsync(report, ct);

    public Task<CaseReport?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        context.CaseReports.FirstOrDefaultAsync(r => r.Id == id, ct);

    public Task<int> CountByContactPhoneSinceAsync(
        string contactPhone, DateTime sinceUtc, CancellationToken ct = default) =>
        context.CaseReports.CountAsync(
            r => r.ContactPhone == contactPhone && r.CreatedAt >= sinceUtc, ct);

    public Task<int> CountByIpHashSinceAsync(
        string ipHash, DateTime sinceUtc, CancellationToken ct = default) =>
        context.CaseReports.CountAsync(
            r => r.IpHash == ipHash && r.CreatedAt >= sinceUtc, ct);

    public async Task<IReadOnlyList<CaseReportRow>> ListForHakimAsync(
        CaseReportStatus? status, CancellationToken ct = default)
    {
        var query = context.CaseReports.AsNoTracking();
        if (status is not null)
            query = query.Where(r => r.Status == status.Value);

        // تنبيه التكرار بيتحسب على كل البلاغات مش على الفلتر
        // الحالي: بلاغ أقدم بنفس الرقم حتى لو حالته «خلص» ومش
        // ظاهر في القايمة دي يفضل منبّه الحكيم
        var rows = await query
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                Report = r,
                IsPossibleDuplicate = context.CaseReports.Any(older =>
                    older.ContactPhone == r.ContactPhone
                    && older.CreatedAt < r.CreatedAt)
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new CaseReportRow(r.Report, r.IsPossibleDuplicate))
            .ToList();
    }

    public Task<bool> HasOlderReportWithPhoneAsync(
        string contactPhone, DateTime beforeUtc, CancellationToken ct = default) =>
        context.CaseReports.AnyAsync(
            r => r.ContactPhone == contactPhone && r.CreatedAt < beforeUtc, ct);

    public Task<int> CountNewAsync(CancellationToken ct = default) =>
        context.CaseReports.CountAsync(r => r.Status == CaseReportStatus.New, ct);
}
