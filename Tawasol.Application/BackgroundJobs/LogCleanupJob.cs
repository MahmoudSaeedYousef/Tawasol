using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.BackgroundJobs;

/// <summary>
/// تنضيف يومي لجدول سجل الأخطاء: بالعمر أولاً، وبعدها الحد الأقصى لعدد الصفوف كشبكة أمان.
/// </summary>
public class LogCleanupJob(
    ILogMaintenanceService logMaintenanceService,
    IOptions<ErrorLogOptions> options,
    ILogger<LogCleanupJob> logger) : IInvocable
{
    public async Task Invoke()
    {
        var settings = options.Value;
        if (!settings.Enabled) return;

        try
        {
            var deletedByAge = await logMaintenanceService.DeleteOlderThanAsync(CancellationToken.None);
            var deletedByCap = await logMaintenanceService.TrimToMaxRowsAsync(CancellationToken.None);

            if (deletedByAge + deletedByCap > 0)
            {
                logger.LogInformation(
                    "تم تنضيف جدول اللوج: {ByAge} صف أقدم من {Days} يوم، و{ByCap} صف زيادة عن {MaxRows} صف",
                    deletedByAge, settings.RetentionDays, deletedByCap, settings.MaxRows);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "فشل تنضيف جدول اللوج");
        }
    }
}
