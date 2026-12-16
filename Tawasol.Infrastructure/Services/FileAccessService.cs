using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

// صلاحية قراءة ملف: بنربط المسار المحفوظ (/uploads/<folder>/<name>) بالسجل اللي أنشأه
public class FileAccessService(AppDbContext context) : IFileAccessService
{
    public async Task<bool> CanReadAsync(string path, Guid? userId, string? role, CancellationToken ct = default)
    {
        var stored = Normalize(path);
        if (stored == null) return false;

        // الحكيم بيشوف كل الملفات
        if (CaseAccess.IsHakim(role)) return true;

        // الصور الأصلية (قبل الطمس) للحكيم بس، ومفيش أي مسار تاني بيرجّعها.
        // الفحص ده قبل أي قاعدة تانية عشان حتى لو المسار اتسرب لحد، يترفض.
        var isOriginal = await context.Set<CaseAttachment>().AsNoTracking()
            .AnyAsync(a => a.OriginalFilePath == stored, ct);

        if (isOriginal) return false;

        // مرفقات الحالة: صورة العرض بنفس قواعد رؤية الحالة، ومستند
        // الإثبات الحساس لصاحب الحالة والباحث المسؤول والحكيم فقط
        // (حتى لو الحالة منشورة والرابط اتسرب لمتبرع).
        var attachment = await context.Set<CaseAttachment>().AsNoTracking()
            .Where(a => a.FilePath == stored)
            .Select(a => new { a.CaseId, a.Kind })
            .FirstOrDefaultAsync(ct);

        if (attachment != null)
        {
            var @case = await context.Cases.AsNoTracking()
                .Include(c => c.VerificationReports)
                .FirstOrDefaultAsync(c => c.Id == attachment.CaseId, ct);

            if (@case == null) return false;

            return attachment.Kind == Tawasol.Domain.Enums.CaseAttachmentKind.Evidence
                ? CaseVisibility.CanSeeSensitiveDetails(@case, userId, role)
                : CaseAccess.CanView(@case, userId, role);
        }

        // صور التقارير الميدانية: صاحب التقرير، وصاحب الحالة، والباحث
        // المسؤول عنها (الحالة في مراحل البحث) — نفس قاعدة نص التقرير.
        // أي مستخدم عادي أو باحث مالوش علاقة بالحالة المنشورة مرفوض.
        var report = await context.Set<VerificationReportAttachment>().AsNoTracking()
            .Where(a => a.FilePath == stored)
            .Join(context.VerificationReports.AsNoTracking(),
                a => a.VerificationReportId, r => r.Id,
                (a, r) => new { r.ResearcherId, r.CaseId })
            .FirstOrDefaultAsync(ct);

        if (report != null)
        {
            if (userId.HasValue && report.ResearcherId == userId.Value) return true;

            var reportCase = await context.Cases.AsNoTracking()
                .Include(c => c.VerificationReports)
                .FirstOrDefaultAsync(c => c.Id == report.CaseId, ct);

            return reportCase != null
                && CaseVisibility.CanSeeSensitiveDetails(reportCase, userId, role);
        }

        // إثبات تبرع مالي: صاحبه أو باحث
        var donationDonor = await context.Donations.AsNoTracking()
            .Where(d => d.ProofPictureUrl == stored)
            .Select(d => (Guid?)d.DonorId)
            .FirstOrDefaultAsync(ct);

        if (donationDonor.HasValue)
            return (userId.HasValue && donationDonor.Value == userId.Value) || CaseAccess.IsResearcher(role);

        // إيصال تبرع مالي: صاحبه بس (والحكيم اتفحص فوق).
        // الإيصال فيه بيانات المتبرع، فمش بيتفتح للباحث زي صورة الإثبات.
        var receiptDonor = await context.Donations.AsNoTracking()
            .Where(d => d.ReceiptUrl == stored)
            .Select(d => (Guid?)d.DonorId)
            .FirstOrDefaultAsync(ct);

        if (receiptDonor.HasValue)
            return userId.HasValue && receiptDonor.Value == userId.Value;

        // صورة تسليم أو إثبات تعهد عيني (صورة وقت التعهد، صورة الإثبات اللي المتعهد
        // رفعها بعد القبول، أو صورة التسليم): صاحبها أو باحث
        var inKindDonor = await context.InKindDonations.AsNoTracking()
            .Where(d => d.DeliveryPhotoUrl == stored
                        || d.EvidencePhotoUrl == stored
                        || d.ProofPhotoUrl == stored)
            .Select(d => (Guid?)d.DonorId)
            .FirstOrDefaultAsync(ct);

        if (inKindDonor.HasValue)
            return (userId.HasValue && inKindDonor.Value == userId.Value) || CaseAccess.IsResearcher(role);

        // صورة بطاقة المستخدم: صاحبها بس (والحكيم اتفحص فوق).
        // الصورة دي فيها بيانات هوية، فمش بتتفتح لأي حد تاني ولا في أي رد عام.
        var identityOwner = await context.Users.AsNoTracking()
            .Where(u => u.IdentityImageUrl == stored)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

        if (identityOwner.HasValue)
            return userId.HasValue && identityOwner.Value == userId.Value;

        // ملف مش مربوط بأي سجل معروف: مرفوض
        return false;
    }

    // "/uploads/cases/x.jpg" أو "cases/x.jpg" → "/uploads/cases/x.jpg"
    private static string? Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        var p = path.Trim().Replace('\\', '/').TrimStart('/');
        if (p.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase))
            p = p.Substring("uploads/".Length);

        return p.Length == 0 ? null : "/uploads/" + p;
    }
}
