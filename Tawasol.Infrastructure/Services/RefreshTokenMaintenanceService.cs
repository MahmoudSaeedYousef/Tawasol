using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

// حذف صفوف رموز التجديد اللي انتهى سقف عائلتها المطلق من أكثر من 30 يوم،
// على دفعات صغيرة. الصفوف دي ميتة حسابياً (السقف المطلق عدّى) فمش نشطة،
// وبقاؤها قبل كده مطلوب لكشف إعادة الاستخدام.
public class RefreshTokenMaintenanceService(
    AppDbContext dbContext,
    ILogger<RefreshTokenMaintenanceService> logger) : IRefreshTokenMaintenanceService
{
    // الصفوف بتفضل 30 يوم بعد السقف المطلق قبل الحذف
    private static readonly TimeSpan RetentionAfterAbsoluteExpiry = TimeSpan.FromDays(30);

    private const int BatchSize = 500;
    private const int MaxBatchesPerRun = 20;

    public async Task<int> DeleteExhaustedTokensAsync(CancellationToken ct = default)
    {
        var cutoff = DateTime.UtcNow - RetentionAfterAbsoluteExpiry;
        var deletedTotal = 0;

        for (var batch = 0; batch < MaxBatchesPerRun; batch++)
        {
            // السقف المطلق اللي عدّى = صف ميت. الصفوف القديمة اللي ملهاش
            // سقف مطلق (لو حصل) بتتحسب بانتهائها العادي.
            var expired = await dbContext.RefreshTokens
                .Where(t => (t.AbsoluteExpiresAt != null && t.AbsoluteExpiresAt < cutoff)
                            || (t.AbsoluteExpiresAt == null && t.ExpiresAt < cutoff))
                .OrderBy(t => t.ExpiresAt)
                .Take(BatchSize)
                .ToListAsync(ct);

            if (expired.Count == 0) break;

            dbContext.RefreshTokens.RemoveRange(expired);
            await dbContext.SaveChangesAsync(ct);
            deletedTotal += expired.Count;

            if (expired.Count < BatchSize) break;
        }

        if (deletedTotal > 0)
        {
            logger.LogInformation(
                "حذف {Count} رمز تجديد منتهي نهائياً (السقف المطلق أقدم من {Cutoff:o})",
                deletedTotal, cutoff);
        }

        return deletedTotal;
    }
}
