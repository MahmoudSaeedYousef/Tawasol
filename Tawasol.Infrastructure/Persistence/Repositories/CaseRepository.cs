using Tawasol.Application.Common.Security;
using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class CaseRepository(AppDbContext context) : BaseRepository<Case>(context), ICaseRepository
{
    public Task<Case?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) =>
        Context.Cases.AsNoTracking().Include(c => c.Items).Include(c => c.Attachments)
            .FirstOrDefaultAsync(c => c.IdempotencyKey == key, ct);

    // الحالات المفتوحة لصاحبها: تعريفها في CaseAccess.OpenStatuses
    // (مراجعة/بحث/منشورة؛ المكتملة والمرفوضة برّه).
    public Task<int> CountOpenByCreatorAsync(Guid createdBy, CancellationToken ct = default) =>
        Context.Cases.AsNoTracking()
            .CountAsync(c => c.CreatedBy == createdBy
                && CaseAccess.OpenStatuses.Contains(c.Status), ct);

    public Task<Case?> GetSuggestedOpenCaseAsync(Guid excludeCaseId, CancellationToken ct = default) =>
        Context.Cases.AsNoTracking()
            .Where(c => c.Id != excludeCaseId
                && c.Status == CaseStatus.Published
                && c.IsPublished
                && !c.IsAwaitingIdentity
                && c.CollectedAmount + c.PledgedAmount < c.TargetAmount)
            .OrderBy(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

    public async Task<List<Case>> GetAwaitingIdentityByCreatorAsync(Guid createdBy, CancellationToken ct = default)
    {
        return await Context.Cases
            .Where(c => c.IsAwaitingIdentity && c.CreatedBy == createdBy)
            .ToListAsync(ct);
    }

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
    // قفل صف الحالة: بيتنادى قبل أي قراءة في ترانزاكشن التعهد
    public async Task<Case?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default)
    {
        return await Context.Cases
            .FromSqlInterpolated($"SELECT * FROM [Cases] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {id}")
            .FirstOrDefaultAsync(ct);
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
    public async Task<Case?> GetWithAttachmentsAsync(Guid id, CancellationToken ct = default)
    {
        return await Context.Cases
            .AsNoTracking()
            .Include(c => c.Attachments)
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
        // المكتملة = Fulfilled، والموقوفة عن النشر مش داخلة في أرقام القرية.
        var fulfilledCasesCount = await Context.Cases.AsNoTracking()
            .Where(c => c.Status == CaseStatus.Fulfilled && c.IsPublished && !c.IsAwaitingIdentity)
            .CountAsync(cancellationToken);

        var receivedItemCount= await Context.CaseItems.AsNoTracking()
            .Where(c => c.Status == CaseItemStatus.Delivered
                        && Context.Cases.Any(x => x.Id == c.CaseId && x.IsPublished && !x.IsAwaitingIdentity))
            .CountAsync(cancellationToken);

        var totalAmount =  await Context.Donations.AsNoTracking()
            .Where(c => c.Status == DonationStatus.Verified && c.Type == DonationType.Financial)
            .SumAsync(b => b.Amount, cancellationToken: cancellationToken);

        
        return (receivedItemCount,fulfilledCasesCount,totalAmount??0);
    }

    // حذف الحالة وكل ما يتعلق بها. المسارات بتتجمع قبل أي حذف، والصفوف بتتشال
    // من الأوراق للجذر عشان مفيش foreign key يمنع. لازم يتنفّذ جوه ترانزاكشن.
    public async Task<CaseCascadeResult?> DeleteCascadeAsync(Guid caseId, CancellationToken ct = default)
    {
        var exists = await Context.Cases.AsNoTracking().AnyAsync(c => c.Id == caseId, ct);
        if (!exists)
            return null;

        var itemIds = await Context.CaseItems.AsNoTracking()
            .Where(i => i.CaseId == caseId)
            .Select(i => i.Id)
            .ToListAsync(ct);

        var reportIds = await Context.VerificationReports.AsNoTracking()
            .Where(r => r.CaseId == caseId)
            .Select(r => r.Id)
            .ToListAsync(ct);

        // 1) كل الملفات المرتبطة، قبل أي حذف: الرول باك في SQL مش بيرجع ملفات اتشالت
        var filePaths = new List<string>();

        filePaths.AddRange(await Context.Set<CaseAttachment>().AsNoTracking()
            .Where(a => a.CaseId == caseId)
            .Select(a => a.FilePath)
            .ToListAsync(ct));

        // الصورة الأصلية قبل الطمس ملف حقيقي على الديسك كمان، فبيتمسح مع الحالة
        filePaths.AddRange(await Context.Set<CaseAttachment>().AsNoTracking()
            .Where(a => a.CaseId == caseId && a.OriginalFilePath != null)
            .Select(a => a.OriginalFilePath!)
            .ToListAsync(ct));

        if (reportIds.Count > 0)
        {
            filePaths.AddRange(await Context.Set<VerificationReportAttachment>().AsNoTracking()
                .Where(a => reportIds.Contains(a.VerificationReportId))
                .Select(a => a.FilePath)
                .ToListAsync(ct));
        }

        filePaths.AddRange(await Context.Donations.AsNoTracking()
            .Where(d => d.CaseId == caseId
                        || (d.CaseItemId != null && itemIds.Contains(d.CaseItemId.Value)))
            .Where(d => d.ProofPictureUrl != null)
            .Select(d => d.ProofPictureUrl!)
            .ToListAsync(ct));

        if (itemIds.Count > 0)
        {
            var pledgePhotos = await Context.InKindDonations.AsNoTracking()
                .Where(d => itemIds.Contains(d.CaseItemId))
                .Select(d => new { d.EvidencePhotoUrl, d.DeliveryPhotoUrl })
                .ToListAsync(ct);

            foreach (var photo in pledgePhotos)
            {
                if (!string.IsNullOrWhiteSpace(photo.EvidencePhotoUrl))
                    filePaths.Add(photo.EvidencePhotoUrl!);
                if (!string.IsNullOrWhiteSpace(photo.DeliveryPhotoUrl))
                    filePaths.Add(photo.DeliveryPhotoUrl!);
            }
        }

        // 2) الحذف: التبرعات الأول (FK بـ NO ACTION)، وبعدها التعهدات العينية
        // (مربوطة بالبند من غير FK)، والإشعارات، والتقارير ومرفقاتها، ومرفقات الحالة،
        // والأحداث، والبنود. كلهم قبل الجذر.
        // أماكن طابور الدفع بتتشال مع الحالة (FK بـ Restrict).
        // الفائض اللي قصد الحالة دي ما بيتمسحش: فلوس اتحوّلت فعلاً
        // ولسه مستنية قرار الحكيم، وسجلها بيضل حتى لو الحالة اتشالت.
        await Context.DonationQueueEntries
            .Where(h => h.CaseId == caseId)
            .ExecuteDeleteAsync(ct);

        var donations = await Context.Donations
            .Where(d => d.CaseId == caseId)
            .ExecuteDeleteAsync(ct);

        if (itemIds.Count > 0)
        {
            donations += await Context.Donations
                .Where(d => d.CaseItemId != null && itemIds.Contains(d.CaseItemId.Value))
                .ExecuteDeleteAsync(ct);
        }

        var inKindDonations = itemIds.Count == 0
            ? 0
            : await Context.InKindDonations
                .Where(d => itemIds.Contains(d.CaseItemId))
                .ExecuteDeleteAsync(ct);

        var notifications = await Context.Notifications
            .Where(n => n.CaseId == caseId)
            .ExecuteDeleteAsync(ct);

        var reportAttachments = reportIds.Count == 0
            ? 0
            : await Context.Set<VerificationReportAttachment>()
                .Where(a => reportIds.Contains(a.VerificationReportId))
                .ExecuteDeleteAsync(ct);

        var reports = reportIds.Count == 0
            ? 0
            : await Context.VerificationReports
                .Where(r => r.CaseId == caseId)
                .ExecuteDeleteAsync(ct);

        var attachments = await Context.Set<CaseAttachment>()
            .Where(a => a.CaseId == caseId)
            .ExecuteDeleteAsync(ct);

        var events = await Context.CaseEvents
            .Where(e => e.CaseId == caseId)
            .ExecuteDeleteAsync(ct);

        var items = await Context.CaseItems
            .Where(i => i.CaseId == caseId)
            .ExecuteDeleteAsync(ct);

        // الجذر بيتشال من الـ ChangeTracker (Remove) مش بـ ExecuteDelete،
        // فالحذف بيتم مع الحفظ اللي جوه الـ commit بتاع نفس الترانزاكشن.
        var caseToDelete = await Context.Cases.FirstAsync(c => c.Id == caseId, ct);
        var wasPubliclyVisible = CaseAccess.IsPubliclyVisible(caseToDelete);
        Context.Cases.Remove(caseToDelete);

        return new CaseCascadeResult(filePaths, donations, inKindDonations, items, attachments,
            reports, reportAttachments, events, notifications, wasPubliclyVisible);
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
        string? governorate = null,
        string? village = null,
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

            // إيقاف النشر بيخفي الحالة عن الناس بس: صاحبها والباحث في
            // مراحل البحث يفضلوا شايفينها في قوائمهم. قبل كده IsPublished
            // كانت بوابة على الكل، فأي حالة بحث علمها مقفول تظهر عند
            // الحكيم وتختفي من «مهامي» الباحث.
            query = query.Where(c =>
                (c.IsPublished && publicStatuses.Contains(c.Status))
                || c.CreatedBy == viewerId
                || (isResearcher && researchStatuses.Contains(c.Status)));

            // الحالة المستنية تأكيد هوية صاحبها: صاحبها بس، إلا لو الحكيم
            // طلب بحثها (NeedsResearch) فالباحث يشوفها في مهامه — نفس
            // قاعدة CaseAccess.CanView بالظبط.
            query = query.Where(c => !c.IsAwaitingIdentity
                || c.CreatedBy == viewerId
                || (isResearcher && c.Status == CaseStatus.NeedsResearch));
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

        // فلتر المكان (اختياري): محافظة و/أو قرية. القيمة الفاضية بتتجاهل،
        // وكذلك قيمة لسه مفيش ولا حالة فيها (زي أول ما نضيف الحقل والبيانات
        // كلها فاضية): الفلتر بيتشال والقايمة بترجع زي دلوقتي بالظبط.
        var governorateValue = governorate?.Trim();
        if (!string.IsNullOrEmpty(governorateValue)
            && await Context.Cases.AsNoTracking()
                .AnyAsync(c => c.Governorate == governorateValue, ct))
        {
            query = query.Where(c => c.Governorate == governorateValue);
        }

        var villageValue = village?.Trim();
        if (!string.IsNullOrEmpty(villageValue)
            && await Context.Cases.AsNoTracking()
                .AnyAsync(c => c.Village == villageValue, ct))
        {
            query = query.Where(c => c.Village == villageValue);
        }

        // العد على أعمدة الحالة بس: الـIncludes بتوع الـCollections بتضاعف
        // صفوف الحالة الواحدة في الاستعلام، فالعد عليها بيرجّع رقم أكبر من
        // الحقيقة. البروجيكشن بيسقط الـIncludes فبيرجّع عدد الحالات الحقيقي.
        var totalCount = await query.Select(c => c.Id).Distinct().CountAsync(ct);
    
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

        // AsSplitQuery: الاستعلام الواحد المضموم بيرجّع الحالة مرة لكل تركيبة
        // من (Donations × Attachments × Items × VerificationReports) مع
        // AsNoTracking، فتظهر مكررة في القوايم. الاستعلامات المنفصلة بترجّع
        // كل حالة مرة واحدة، والـSkip/Take بيتطبّقوا على الحالات نفسها.
        var cases = await ordered
            .AsSplitQuery()
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (cases, totalCount);
    }
}
