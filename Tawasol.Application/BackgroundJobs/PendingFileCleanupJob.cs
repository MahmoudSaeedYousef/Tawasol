using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.BackgroundJobs;

// إعادة محاولة حذف الملفات اللي فشلت بعد حذف صفوفها (ملف مقفول، تخزين واقع، ...).
// الطابور في الداتابيز، فالملفات بتفضل معروفة حتى لو السيرفر اتقفل.
public class PendingFileCleanupJob(
    IFileCleanupService fileCleanupService,
    ILogger<PendingFileCleanupJob> logger) : IInvocable
{
    public async Task Invoke()
    {
        var result = await fileCleanupService.ProcessPendingAsync(500, null, CancellationToken.None);

        if (result.Deleted > 0 || result.Failed > 0)
            logger.LogInformation("تنظيف ملفات الحذف: اتمسح {Deleted}، فشل {Failed}", result.Deleted, result.Failed);
    }
}
