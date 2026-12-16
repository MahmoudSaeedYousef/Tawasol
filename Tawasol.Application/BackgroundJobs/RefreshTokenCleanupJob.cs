using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.BackgroundJobs;

/// <summary>
/// تنضيف يومي لصفوف رموز التجديد اللي انتهى سقف عائلتها المطلق من
/// أكثر من 30 يوم. الصفوف المبطلة بتفضل قبل كده عشان كشف إعادة
/// الاستخدام، والصفوف السارية ما بتتمسش إطلاقاً.
/// </summary>
public class RefreshTokenCleanupJob(
    IRefreshTokenMaintenanceService maintenanceService,
    ILogger<RefreshTokenCleanupJob> logger) : IInvocable
{
    public async Task Invoke()
    {
        try
        {
            var deleted = await maintenanceService.DeleteExhaustedTokensAsync(CancellationToken.None);

            if (deleted > 0)
            {
                logger.LogInformation(
                    "تم تنضيف رموز التجديد المنتهية نهائياً: {Count} صف", deleted);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "فشل تنضيف رموز التجديد المنتهية");
        }
    }
}
