using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Infrastructure.Persistence.Repositories;

// حذف نهائي لمستخدم: بيجمع الخطة الأول (أرقام + مسارات ملفات)، وبعدين بيحذف
// من الأوراق للجذر جوه ترانزاكشن. أرقام الحالات التانية بتتعاد حسابها عشان
// ماتفضلش متضخمة بتبرعات اتحذفت.
public class UserDeletionRepository(AppDbContext context) : IUserDeletionRepository
{
    public async Task<UserDeletionPlan?> BuildPlanAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await context.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.FullName, u.IdentityImageUrl })
            .FirstOrDefaultAsync(ct);

        if (user is null) return null;

        var caseIds = await context.Cases.AsNoTracking()
            .Where(c => c.CreatedBy == userId)
            .Select(c => c.Id)
            .ToListAsync(ct);

        var itemIds = caseIds.Count == 0
            ? new List<Guid>()
            : await context.CaseItems.AsNoTracking()
                .Where(i => caseIds.Contains(i.CaseId))
                .Select(i => i.Id)
                .ToListAsync(ct);

        var reportIds = caseIds.Count == 0
            ? new List<Guid>()
            : await context.VerificationReports.AsNoTracking()
                .Where(r => caseIds.Contains(r.CaseId))
                .Select(r => r.Id)
                .ToListAsync(ct);

        var donations = await context.Donations.AsNoTracking()
            .Where(d => d.DonorId == userId)
            .Select(d => new { d.CaseId, d.ProofPictureUrl, d.ReceiptUrl })
            .ToListAsync(ct);

        var donationsOnOwnCases = caseIds.Count == 0
            ? new List<Guid?>()
            : await context.Donations.AsNoTracking()
                .Where(d => d.CaseId != null && caseIds.Contains(d.CaseId.Value) && d.DonorId != userId)
                .Select(d => d.CaseId)
                .ToListAsync(ct);

        var inKindDonations = await context.InKindDonations.AsNoTracking()
            .Where(d => d.DonorId == userId || (itemIds.Count > 0 && itemIds.Contains(d.CaseItemId)))
            .Select(d => new { d.ProofPhotoUrl, d.EvidencePhotoUrl, d.DeliveryPhotoUrl })
            .ToListAsync(ct);

        var filePaths = new List<string>();

        if (!string.IsNullOrWhiteSpace(user.IdentityImageUrl))
            filePaths.Add(user.IdentityImageUrl!);

        filePaths.AddRange(donations
            .SelectMany(d => new[] { d.ProofPictureUrl, d.ReceiptUrl })
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!));

        // إيصالات وصور تبرعات ناس تانية على حالات المستخدم: بتتشال مع الحالة
        if (caseIds.Count > 0)
        {
            var ownCaseFiles = await context.Donations.AsNoTracking()
                .Where(d => d.CaseId != null && caseIds.Contains(d.CaseId.Value) && d.DonorId != userId)
                .Select(d => new { d.ProofPictureUrl, d.ReceiptUrl })
                .ToListAsync(ct);

            filePaths.AddRange(ownCaseFiles
                .SelectMany(d => new[] { d.ProofPictureUrl, d.ReceiptUrl })
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!));
        }

        filePaths.AddRange(inKindDonations
            .SelectMany(d => new[] { d.ProofPhotoUrl, d.EvidencePhotoUrl, d.DeliveryPhotoUrl })
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!));

        var caseAttachments = 0;
        if (caseIds.Count > 0)
        {
            var attachments = await context.Set<CaseAttachment>().AsNoTracking()
                .Where(a => caseIds.Contains(a.CaseId))
                .Select(a => new { a.FilePath, a.OriginalFilePath })
                .ToListAsync(ct);

            caseAttachments = attachments.Count;

            filePaths.AddRange(attachments
                .SelectMany(a => new[] { a.FilePath, a.OriginalFilePath })
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!));

            if (reportIds.Count > 0)
            {
                filePaths.AddRange(await context.Set<VerificationReportAttachment>().AsNoTracking()
                    .Where(a => reportIds.Contains(a.VerificationReportId))
                    .Select(a => a.FilePath)
                    .ToListAsync(ct));
            }
        }

        var notifications = await context.Notifications.CountAsync(n => n.UserId == userId, ct);
        var points = await context.PointsTransactions.CountAsync(p => p.UserId == userId, ct);
        var tokens = await context.RefreshTokens.CountAsync(t => t.UserId == userId, ct);
        var reports = reportIds.Count;

        // حالات ناس تانية عليها تبرعات من المستخدم: أرقامها هتتعدل
        var otherCasesAffected = donations
            .Where(d => d.CaseId.HasValue && !caseIds.Contains(d.CaseId.Value))
            .Select(d => d.CaseId!.Value)
            .Distinct()
            .Count();

        return new UserDeletionPlan(
            user.Id,
            user.FullName,
            caseIds.Count,
            caseAttachments,
            reports,
            donations.Count,
            donationsOnOwnCases.Count,
            inKindDonations.Count,
            notifications,
            points,
            tokens,
            otherCasesAffected,
            filePaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    public async Task<int> DeleteAsync(UserDeletionPlan plan, CancellationToken ct = default)
    {
        var userId = plan.UserId;

        var caseIds = await context.Cases
            .Where(c => c.CreatedBy == userId)
            .Select(c => c.Id)
            .ToListAsync(ct);

        var itemIds = caseIds.Count == 0
            ? new List<Guid>()
            : await context.CaseItems
                .Where(i => caseIds.Contains(i.CaseId))
                .Select(i => i.Id)
                .ToListAsync(ct);

        var reportIds = caseIds.Count == 0
            ? new List<Guid>()
            : await context.VerificationReports
                .Where(r => caseIds.Contains(r.CaseId))
                .Select(r => r.Id)
                .ToListAsync(ct);

        // الحالات التانية اللي عليها تبرعات من المستخدم: بنجيبها قبل الحذف
        var affectedOtherCaseIds = await context.Donations
            .Where(d => d.DonorId == userId && d.CaseId != null && !caseIds.Contains(d.CaseId.Value))
            .Select(d => d.CaseId!.Value)
            .Distinct()
            .ToListAsync(ct);

        // 1) التبرعات: تبرعاته هو، وتبرعات الناس على حالاته (FK بـ Restrict)
        await context.Donations.Where(d => d.DonorId == userId).ExecuteDeleteAsync(ct);

        if (caseIds.Count > 0)
            await context.Donations
                .Where(d => d.CaseId != null && caseIds.Contains(d.CaseId.Value))
                .ExecuteDeleteAsync(ct);

        // 2) التعهدات العينية: بتاعته، أو على بنود حالاته
        await context.InKindDonations.Where(d => d.DonorId == userId).ExecuteDeleteAsync(ct);

        if (itemIds.Count > 0)
            await context.InKindDonations
                .Where(d => itemIds.Contains(d.CaseItemId))
                .ExecuteDeleteAsync(ct);

        // 3) نقاطه وإشعاراته وتوكناته
        await context.PointsTransactions.Where(p => p.UserId == userId).ExecuteDeleteAsync(ct);
        await context.Notifications.Where(n => n.UserId == userId).ExecuteDeleteAsync(ct);
        await context.RefreshTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);

        // 4) حالاته: إشعارات الناس عنها، تقاريرها ومرفقاتها، مرفقاتها، أحداثها، بنودها
        if (caseIds.Count > 0)
        {
            await context.Notifications
                .Where(n => n.CaseId != null && caseIds.Contains(n.CaseId.Value))
                .ExecuteDeleteAsync(ct);

            if (reportIds.Count > 0)
                await context.Set<VerificationReportAttachment>()
                    .Where(a => reportIds.Contains(a.VerificationReportId))
                    .ExecuteDeleteAsync(ct);

            await context.VerificationReports
                .Where(r => caseIds.Contains(r.CaseId))
                .ExecuteDeleteAsync(ct);

            await context.Set<CaseAttachment>()
                .Where(a => caseIds.Contains(a.CaseId))
                .ExecuteDeleteAsync(ct);

            await context.CaseEvents
                .Where(e => caseIds.Contains(e.CaseId))
                .ExecuteDeleteAsync(ct);

            await context.CaseItems
                .Where(i => caseIds.Contains(i.CaseId))
                .ExecuteDeleteAsync(ct);

            await context.Cases
                .Where(c => caseIds.Contains(c.Id))
                .ExecuteDeleteAsync(ct);
        }

        // 5) المستخدم نفسه (بيتحفظ مع الحفظ اللي جوه الـ commit)
        var user = await context.Users.FirstAsync(u => u.Id == userId, ct);
        context.Users.Remove(user);

        // 6) أرقام الحالات التانية اللي كان ليه تبرعات فيها: بنعيد حسابها من
        // التبرعات الباقية، عشان ما تفضلش متضخمة بتبرعات اتحذفت
        foreach (var caseId in affectedOtherCaseIds)
        {
            var @case = await context.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (@case is null) continue;

            var collected = await context.Donations
                .Where(d => d.CaseId == caseId
                            && d.Type == DonationType.Financial
                            && (d.Status == DonationStatus.Verified || d.Status == DonationStatus.Delivered))
                .SumAsync(d => d.Amount ?? 0, ct);

            var pledged = await context.Donations
                .Where(d => d.CaseId == caseId
                            && d.Type == DonationType.Financial
                            && d.Status == DonationStatus.Pending
                            && !d.IsGuestDonation)
                .SumAsync(d => d.Amount ?? 0, ct);

            @case.CollectedAmount = collected;
            @case.SetPledgedAmount(pledged);
        }

        return affectedOtherCaseIds.Count;
    }
}
