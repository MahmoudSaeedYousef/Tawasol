using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.BackgroundJobs;

// تنفيذ حذف الحسابات اللي ميعادها جه (30 يوم من الطلب الموثّق) ومسح
// صور البطاقات المرفوضة اللي عدّى 30 يوم على رفضها. بيشتغل كل ساعة
// ومرة عند بدء التشغيل، فأي ميعاد فات والسيرفر واقف بيتنفذ أول ما
// يرجع. الملفات بتتمسح من طابور الحذف بعد حفظ إخفاء الهوية.
public class AccountDeletionJob(
    IAccountDeletionService accountDeletionService,
    IFileCleanupService fileCleanupService,
    TimeProvider timeProvider,
    ILogger<AccountDeletionJob> logger) : IInvocable
{
    public async Task Invoke()
    {
        try
        {
            var result = await accountDeletionService.ProcessDueAsync(
                timeProvider.GetUtcNow().UtcDateTime, CancellationToken.None);

            if (result.AccountsDeleted > 0 || result.RejectedIdentityImagesDeleted > 0)
            {
                logger.LogWarning(
                    "تنفيذ حذف الحسابات: {Accounts} حساب اتجهّلت هويته، " +
                    "{Images} صورة بطاقة مرفوضة اتمسحت، {Files} ملف في طابور الحذف",
                    result.AccountsDeleted,
                    result.RejectedIdentityImagesDeleted,
                    result.FilesQueued);
            }

            if (result.FilesQueued > 0)
                await fileCleanupService.ProcessPendingAsync(500, null, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // فشل تشغيلة ما يوقعش التطبيق: اللي ميعاده جه هيفضل مستحق
            // ويتنفذ في التشغيلة اللي بعدها.
            logger.LogError(ex, "فشل تنفيذ حذف الحسابات المستحقة، وهيتعاد في التشغيلة الجاية");
        }
    }
}
