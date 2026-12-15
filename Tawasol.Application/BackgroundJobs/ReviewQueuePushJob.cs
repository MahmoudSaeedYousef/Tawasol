using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Notifications.ReviewQueue;

namespace Tawasol.Application.BackgroundJobs;

/// <summary>
/// توصيل الـpush المجمّع المستحق بمرور الوقت: طابور صغير عدى عليه أربع
/// ساعات، أو تنبيه اتأجل بساعات الهدوء (00:00-08:00 القاهرة) أو السقف،
/// أو أعداد اتغيرت بقرارات ما عدّتش على تحديث فوري. المحفوظ والبادج
/// بيوصلوا فورًا وقت الحدث نفسه؛ الجوب ده للتنبيه المؤجل بس، وبيشتغل
/// كل نص ساعة فأقصى تأخير بعد انتهاء الهدوء نص ساعة.
/// </summary>
public class ReviewQueuePushJob(
    IReviewQueueNotifier reviewQueueNotifier,
    ILogger<ReviewQueuePushJob> logger) : IInvocable
{
    public async Task Invoke()
    {
        try
        {
            await reviewQueueNotifier.RefreshAllQueuesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "فشل تحديث إشعارات طوابير المراجعة المجمّعة");
        }
    }
}
