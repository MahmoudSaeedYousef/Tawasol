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

    public Task<bool> HasPendingPledgeOnCaseAsync(Guid donorId, Guid caseId, CancellationToken ct = default)
    {
        // التعهد العيني مربوط بالبند مش بالحالة، فبنوصل للحالة عن طريق البنود.
        // المعلق بس هو اللي بيمنع تعهد جديد: المقبول والمسلّم والمرفوض والملغي بيسمحوا.
        return _context.InKindDonations.AnyAsync(
            d => d.DonorId == donorId
                 && d.Status == DonationStatus.Pending
                 && _context.CaseItems.Any(i => i.Id == d.CaseItemId && i.CaseId == caseId),
            ct);
    }

    public void DeleteRange(IEnumerable<InKindDonation> donations)
    {
        if (donations == null) throw new ArgumentNullException(nameof(donations));

        _context.InKindDonations.RemoveRange(donations);
    }
}
