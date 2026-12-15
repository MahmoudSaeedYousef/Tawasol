using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using Tawasol.Domain.Entities; // تأكد من مسار الـ Entity عندك
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories; // مسار الـ Interface

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class InKindDonationRepository : IInKindDonationRepository
{
    private readonly AppDbContext _context;

    public InKindDonationRepository(AppDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<InKindDonation?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.InKindDonations
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<InKindDonation?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) =>
        _context.InKindDonations.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key, ct);

    public async Task<InKindDonation?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default)
    {
        // نفس سبب فصل البند: نسخة متتبعة قديمة كانت هتخفي تغيير حالة التعهد
        // اللي حصل في ترانزاكشن تانية وخلصت قبل ما ناخد القفل.
        var tracked = _context.ChangeTracker.Entries<InKindDonation>()
            .FirstOrDefault(e => e.Entity.Id == id);
        if (tracked != null) tracked.State = EntityState.Detached;

        return await _context.InKindDonations
            .FromSqlInterpolated($"SELECT * FROM [InKindDonations] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {id}")
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IEnumerable<InKindDonation>> GetByDonorIdAsync(Guid donorId, CancellationToken ct = default)
    {
        return await _context.InKindDonations
            .Where(x => x.DonorId == donorId) // أو اسم الخاصية المربوطة بالـ Donor عندك
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<InKindDonation>> GetByCaseItemIdAsync(Guid caseItemId, CancellationToken ct = default)
    {
        return await _context.InKindDonations
            .Where(x => x.CaseItemId == caseItemId)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<InKindDonation>> GetAllAsync(Expression<Func<InKindDonation, bool>>? predicate = null, CancellationToken ct = default)
    {
        IQueryable<InKindDonation> query = _context.InKindDonations;

        if (predicate != null)
        {
            query = query.Where(predicate);
        }

        return await query.AsNoTracking().ToListAsync(ct);
    }

    public async Task AddAsync(InKindDonation donation, CancellationToken ct = default)
    {
        if (donation == null) throw new ArgumentNullException(nameof(donation));
        
        await _context.InKindDonations.AddAsync(donation, ct);
    }

    public async Task Update(InKindDonation donation, CancellationToken ct = default)
    {
        if (donation == null) throw new ArgumentNullException(nameof(donation));

        // في الـ EF Core الـ Update مش محتاجة Async لأنها بتعدل الـ State في الكاش بس لغاية ما يحصل SaveChanges
        _context.InKindDonations.Update(donation);
    }

    public async Task<IEnumerable<InKindDonation>> GetByDonorIdWithCasesAsync(Guid donorId, CancellationToken ct)
    {
        // جلب التبرعات العينية الخاصة باليوزر مع عمل Include لبيانات الحالة
        var pledges = await _context.InKindDonations
            .Where(d => d.DonorId == donorId)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);
        return pledges;
    }


    public Task<bool> ReferenceCodeExistsAsync(string referenceCode, CancellationToken ct = default)
    {
        return _context.InKindDonations.AnyAsync(x => x.ReferenceCode == referenceCode, ct);
    }

    public async Task<Tawasol.Domain.ValueObjects.InKindDonationRow?> GetByReferenceCodeAsync(
        string referenceCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(referenceCode))
            return null;

        // اسم البند والحالة بيتقروا مع التعهد في نفس الاستعلام، عشان شاشة
        // «تابع تبرعك» ترد بقراءة واحدة من غير Include.
        var row = await _context.InKindDonations
            .AsNoTracking()
            .Where(x => x.ReferenceCode == referenceCode)
            .Select(x => new
            {
                Donation = x,
                ItemName = _context.CaseItems
                    .Where(i => i.Id == x.CaseItemId)
                    .Select(i => i.Name)
                    .FirstOrDefault(),
                CaseId = _context.CaseItems
                    .Where(i => i.Id == x.CaseItemId)
                    .Select(i => (Guid?)i.CaseId)
                    .FirstOrDefault(),
                CaseTitle = (from i in _context.CaseItems
                             join c in _context.Cases on i.CaseId equals c.Id
                             where i.Id == x.CaseItemId
                             select c.Title).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        return row is null
            ? null
            : new Tawasol.Domain.ValueObjects.InKindDonationRow(
                row.Donation, row.ItemName, row.CaseId, row.CaseTitle);
    }

    public void DeleteRange(IEnumerable<InKindDonation> donations)
    {
        if (donations == null) throw new ArgumentNullException(nameof(donations));

        _context.InKindDonations.RemoveRange(donations);
    }
}
