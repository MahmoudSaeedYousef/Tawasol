using Tawasol.Application.Common.Security;
using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class CaseRepository(AppDbContext context) : BaseRepository<Case>(context), ICaseRepository
{
    public async Task<IEnumerable<Case>> GetCasesByStatusAsync(CaseStatus status, CancellationToken ct = default)
    {
        return await Context.Cases
            .Include(c => c.Items)
            .Include(c => c.Attachments)
            .Where(c => c.Status == status)
            .ToListAsync(ct);
    }
    
    public void Update(Case @case)
    {
        context.Cases.Update(@case);
    }
    public override async Task<Case?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Cases
            .Include(c => c.Items)        // 🚀 الحل هنا: إجبار EF Core على تحميل البنود
            .Include(c => c.Attachments)
            .Include(c => c.VerificationReports).ThenInclude(r => r.Attachments)
            .Include(c => c.Donations)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }
    public async Task<Case?> GetByIdWithReportsAsync(Guid id, CancellationToken ct)
    {
        return await context.Cases
            .Include(c => c.VerificationReports)
            .FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<(int receivedItemCount, int fulfilledCasesCount, decimal totalDonationAmount)> GetVillageStatsAsync( CancellationToken cancellationToken)
    {
        // المكتملة = Fulfilled. الحالة المقفولة قبل ما تكتمل مش مكتملة.
        var fulfilledCasesCount = await Context.Cases.AsNoTracking().Where(c => c.Status == CaseStatus.Fulfilled)
            .CountAsync(cancellationToken);

        var receivedItemCount= await Context.CaseItems.AsNoTracking().Where(c => c.Status == CaseItemStatus.Delivered)
            .CountAsync(cancellationToken);

        var totalAmount =  await Context.Donations.AsNoTracking()
            .Where(c => c.Status == DonationStatus.Verified && c.Type == DonationType.Financial)
            .SumAsync(b => b.Amount, cancellationToken: cancellationToken);

        
        return (receivedItemCount,fulfilledCasesCount,totalAmount??0);
    }

    public async Task<(IEnumerable<Case> Cases, int TotalCount)> GetCasesPagedAsync(
        List<CaseStatus> statuses,
        string? searchTerm,
        string? categoryFilter,
        bool? isUrgent,
        int pageNumber,
        int pageSize,
        Guid? ownerId = null,
        Guid? viewerId = null,
        string? viewerRole = null,
        string? sortBy = null,
        CancellationToken ct = default)
    {
        // ⚡ ترتيب نظيف وحقن كل الـ Includes دفعة واحدة مع الـ AsNoTracking في الآخر
        var query = Context.Cases
            // .Include(c => c.Donations.Where(d => d.Status == DonationStatus.Delivered))
            .Include(c => c.Donations)
            .Include(c => c.Attachments)
            .Include(c => c.Items)
            .Include(c => c.VerificationReports).ThenInclude(c=>c.Attachments)
            .AsNoTracking() // كافية جداً مرة واحدة في آخر سلسلة الـ Navigation
            .AsQueryable();

        if (statuses.Count != 0)
        {
            query = query.Where(c => statuses.Contains(c.Status));
        }

        // حالاتي: اللي أنشأها المستخدم نفسه بس
        if (ownerId.HasValue)
        {
            query = query.Where(c => c.CreatedBy == ownerId.Value);
        }

        // قواعد الرؤية: الحكيم كله، صاحب الحالة، الباحث في مراحل البحث، والباقي المنشور/المقفول بس
        if (!CaseAccess.IsHakim(viewerRole))
        {
            var publicStatuses = CaseAccess.PublicStatuses.ToList();
            var researchStatuses = CaseAccess.ResearchStatuses.ToList();
            var isResearcher = CaseAccess.IsResearcher(viewerRole);

            query = query.Where(c =>
                publicStatuses.Contains(c.Status)
                || c.CreatedBy == viewerId
                || (isResearcher && researchStatuses.Contains(c.Status)));
        }
    
        if (isUrgent.HasValue && isUrgent.Value)
        {
            query = query.Where(c => c.Priority > 0 && c.Priority < 5);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            query = query.Where(c => c.Title.Contains(searchTerm) || c.Description.Contains(searchTerm));
        }

        if (!string.IsNullOrWhiteSpace(categoryFilter) && categoryFilter != "0")
        {
            query = query.Where(c => (int)c.CaseType == int.Parse(categoryFilter));
        }

        var totalCount = await query.CountAsync(ct);
    
        // الترتيب: الاستعجال أولاً، وبعده deadline لو اتطلب (الأقرب الأول،
        // واللي من غير ميعاد في الآخر)، وإلا الأحدث إنشاءً زي الأول.
        var ordered = isUrgent.HasValue && isUrgent.Value
            ? query.OrderBy(c => c.Priority)
            : string.Equals(sortBy, "deadline", StringComparison.OrdinalIgnoreCase)
                ? query.OrderBy(c => c.Deadline == null).ThenBy(c => c.Deadline)
                : string.Equals(sortBy, "fulfilledAt", StringComparison.OrdinalIgnoreCase)
                    // المكتملة بترتيب وقت الاكتمال (الأحدث الأول)، واللي من غير وقت في الآخر
                    ? query.OrderBy(c => c.FulfilledAt == null).ThenByDescending(c => c.FulfilledAt)
                    : query.OrderByDescending(c => c.CreatedAt);

        var cases = await ordered
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (cases, totalCount);
    }
}
