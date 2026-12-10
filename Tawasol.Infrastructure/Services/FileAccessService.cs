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

        // مرفقات الحالة: نفس قواعد رؤية الحالة
        var caseId = await context.Set<CaseAttachment>().AsNoTracking()
            .Where(a => a.FilePath == stored)
            .Select(a => (Guid?)a.CaseId)
            .FirstOrDefaultAsync(ct);

        if (caseId.HasValue)
        {
            var @case = await context.Cases.AsNoTracking()
                .Include(c => c.VerificationReports)
                .FirstOrDefaultAsync(c => c.Id == caseId.Value, ct);

            return @case != null && CaseAccess.CanView(@case, userId, role);
        }

        // صور التقارير الميدانية: الباحث صاحب التقرير بس
        var report = await context.Set<VerificationReportAttachment>().AsNoTracking()
            .Where(a => a.FilePath == stored)
            .Join(context.VerificationReports.AsNoTracking(),
                a => a.VerificationReportId, r => r.Id,
                (a, r) => new { r.ResearcherId })
            .FirstOrDefaultAsync(ct);

        if (report != null)
            return userId.HasValue && report.ResearcherId == userId.Value;

        // إثبات تبرع مالي: صاحبه أو باحث
        var donationDonor = await context.Donations.AsNoTracking()
            .Where(d => d.ProofPictureUrl == stored)
            .Select(d => (Guid?)d.DonorId)
            .FirstOrDefaultAsync(ct);

        if (donationDonor.HasValue)
            return (userId.HasValue && donationDonor.Value == userId.Value) || CaseAccess.IsResearcher(role);

        // صورة تسليم أو إثبات تعهد عيني: صاحبها أو باحث
        var inKindDonor = await context.InKindDonations.AsNoTracking()
            .Where(d => d.DeliveryPhotoUrl == stored || d.EvidencePhotoUrl == stored)
            .Select(d => (Guid?)d.DonorId)
            .FirstOrDefaultAsync(ct);

        if (inKindDonor.HasValue)
            return (userId.HasValue && inKindDonor.Value == userId.Value) || CaseAccess.IsResearcher(role);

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
