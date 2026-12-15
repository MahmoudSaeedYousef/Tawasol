using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// عامل الـoutbox الخلفي والموزّع في نفس الوقت: كل دقيقة بياخد
// المستحق من صفوف الإشعارات المجدولة (اللي اتحفظت مع عمليتها
// الأصلية في نفس الترانزاكشن)، يراجع القرار بنفس قواعد المحرك
// وتفضيلات الحساب الحالية (اتشاف؟ انتهى؟ تصنيف اتكتم؟ هدوء
// المستخدم؟ سقف؟ منافسة؟) وبعدين يبعت push واحد لكل مجموعة
// بدل push لكل حدث. في وضع الملخص كل غير الحرج المستحق بيندمج
// في push ملخص واحد. هو المرسل الوحيد للـpush الخارجي: مفيش
// إرسال جوه أي عملية، فمفيش push قبل الحفظ وفشل الإرسال ما
// يبوظش عملية نجحت.
//
// كل محاولة إرسال لها صف في سجل التسليم بنتيجتها وسببها،
// والفشل القابل للإعادة بيتحاول تاني بتراجع متدرج وبحد أقصى
// للمحاولات، والتوكن الميت (Unregistered) بيتنضف من كل حساب
// مسجل عليه. الملخص الواحد بيتحسب push خارجي واحد في سقف
// الـ10، والصامت اللي اتغطى بيه برا الحساب.
public class NotificationDispatchJob(
    INotificationRepository notificationRepository,
    IUserRepository userRepository,
    IFcmService fcmService,
    IUnitOfWork unitOfWork,
    ILogger<NotificationDispatchJob> logger) : IInvocable
{
    // حد إعادة المحاولة: خمس محاولات بتراجع 1 و5 و15 و60 دقيقة
    // بينها، وبعدها الفشل نهائي ومتسجل بسببه بدل محاولات للأبد.
    public const int MaxPushAttempts = 5;
    private static readonly TimeSpan[] RetryBackoff =
    {
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(60),
    };

    public static TimeSpan BackoffForAttempt(int attemptNumber) =>
        RetryBackoff[Math.Clamp(attemptNumber - 1, 0, RetryBackoff.Length - 1)];

    public async Task Invoke()
    {
        var now = DateTime.UtcNow;
        var due = await notificationRepository.GetDueScheduledAsync(now, 200);
        if (due.Count == 0) return;

        foreach (var userGroup in due.GroupBy(n => n.UserId))
        {
            try
            {
                await DispatchForUserAsync(userGroup.Key, userGroup.ToList(), now);
            }
            catch (Exception ex)
            {
                // فشل مستخدم ما يوقفش الباقي، والمستحق هيفضل مجدول.
                logger.LogWarning(ex, "تعذر توزيع إشعارات مستخدم {UserId}", userGroup.Key);
            }
        }
    }

    private async Task DispatchForUserAsync(Guid userId, List<Notification> due, DateTime now)
    {
        var user = await userRepository.GetByIdAsync(userId);
        var (dayStart, dayEnd) = NotificationDecisionEngine.CairoDayBoundsUtc(now);
        var externalSentToday = await notificationRepository.CountExternalPushSentAsync(
            userId, dayStart, dayEnd);

        // تصنيف اتكتم بعد الجدولة ما بيتبعتش: بيتنزل محفوظ وبادج
        // هنا قبل أي دمج، عشان ما يدخلش ملخص غيره بالغلط. الحرج
        // ما بيُكتمش من التصنيفات أصلًا.
        var dispatchable = new List<Notification>();
        foreach (var item in due)
        {
            var category = NotificationCategories.For(
                item.Type, item.Priority, item.RecipientRelation);
            if (user is not null
                && !item.IsRead
                && !user.IsNotificationCategoryEnabled(category))
                item.MarkPushSuppressed(NotificationDecisionReasons.CategoryMuted);
            else
                dispatchable.Add(item);
        }

        // وحدات المنافسة: نفس النوع والحالة ملخص واحد، والأهم الأول.
        // في وضع الملخص كل غير الحرج المستحق وحدة واحدة، فالملخص
        // push واحد مش push لكل نوع. الحرج لوحده دايمًا.
        List<List<Notification>> units;
        if (user?.NotificationDeliveryMode == NotificationDeliveryMode.Summary)
        {
            units = dispatchable
                .Where(n => n.Priority == NotificationPriority.Critical)
                .Select(n => new List<Notification> { n })
                .ToList();
            var summaryUnit = dispatchable
                .Where(n => n.Priority != NotificationPriority.Critical)
                .OrderByDescending(n => n.Priority)
                .ThenBy(n => n.CreatedAt)
                .ToList();
            if (summaryUnit.Count > 0) units.Add(summaryUnit);
        }
        else
        {
            units = dispatchable
                .GroupBy(n => n.GroupKey ?? n.Id.ToString())
                .Select(g => g.OrderByDescending(n => n.Priority).ThenBy(n => n.CreatedAt).ToList())
                .OrderByDescending(u => u[0].Priority)
                .ThenBy(u => u.Min(n => n.CreatedAt))
                .ToList();
        }

        var sentThisRun = 0;
        NotificationPriority? sentPriority = null;

        foreach (var unit in units)
        {
            // المتشاف والمنتهي يتلغي لوحده قبل قرار المجموعة.
            var live = new List<Notification>();
            foreach (var item in unit)
            {
                if (item.IsRead)
                    item.MarkPushCancelled(NotificationDecisionReasons.AlreadySeen);
                else if (item.ExpiresAtUtc.HasValue && item.ExpiresAtUtc.Value <= now)
                    item.MarkPushCancelled(NotificationDecisionReasons.ExpiredOrStale);
                else
                    live.Add(item);
            }
            if (live.Count == 0)
            {
                await unitOfWork.SaveChangesAsync();
                continue;
            }

            var representative = live
                .OrderByDescending(n => n.Priority)
                .ThenByDescending(n => n.CreatedAt)
                .First();

            var decision = NotificationDecisionEngine.DecideDispatch(new NotificationDecisionInput
            {
                Type = representative.Type ?? "notification",
                Relation = representative.RecipientRelation,
                Priority = representative.Priority,
                CaseId = representative.CaseId,
                NowUtc = now,
                ExpiresAtUtc = representative.ExpiresAtUtc,
                NotificationsEnabled = user?.NotificationsEnabled ?? false,
                Category = NotificationCategories.For(
                    representative.Type, representative.Priority,
                    representative.RecipientRelation),
                CategoryEnabled = user?.IsNotificationCategoryEnabled(
                    NotificationCategories.For(
                        representative.Type, representative.Priority,
                        representative.RecipientRelation)) ?? true,
                QuietStartHour = user?.NotificationQuietStartHour
                    ?? NotificationDecisionEngine.QuietStartHourCairo,
                QuietEndHour = user?.NotificationQuietEndHour
                    ?? NotificationDecisionEngine.QuietEndHourCairo,
                DeliveryMode = user?.NotificationDeliveryMode
                    ?? NotificationDeliveryMode.Instant,
                HasDeviceToken = !string.IsNullOrEmpty(user?.DeviceToken),
                ExternalPushSentToday = externalSentToday + sentThisRun,
                GroupCount = live.Count,
                CompetingHigherPriorityDue = sentPriority.HasValue
                    && sentPriority.Value >= representative.Priority
                    && representative.Priority != NotificationPriority.Critical
            });

            switch (decision.Outcome)
            {
                case NotificationDecisionOutcome.PushNow:
                {
                    var sent = await TrySendAsync(user!, representative, live, now);
                    if (sent)
                    {
                        sentThisRun++;
                        sentPriority = representative.Priority;
                    }
                    break;
                }
                case NotificationDecisionOutcome.Deferred:
                case NotificationDecisionOutcome.Grouped:
                    foreach (var item in live)
                        item.ReschedulePush(decision.ScheduledForUtc ?? now.AddMinutes(5), decision.Reason);
                    break;
                case NotificationDecisionOutcome.Cancelled:
                    foreach (var item in live)
                        item.MarkPushCancelled(decision.Reason);
                    break;
                default:
                    foreach (var item in live)
                        item.MarkPushSuppressed(decision.Reason);
                    break;
            }

            logger.LogInformation(
                "توزيع إشعار {Type} لمستخدم {UserId}: {Outcome} ({Reason}) مجموعة {Count} حالة {PushState} محاولات {Attempts}",
                representative.Type, userId, decision.Outcome, decision.Reason,
                live.Count, representative.PushState, representative.PushAttemptCount);

            // حفظ بعد كل وحدة: نتيجة المحاولة تتقفل قبل اللي بعدها،
            // فانهيار في النص ما يعيدش إرسال اللي اتبعت واتسجل.
            await unitOfWork.SaveChangesAsync();
        }
    }

    // محاولة إرسال واحدة لمجموعة: النتيجة بتتسجل على الصف وفي
    // سجل التسليم، والنجاح بس هو اللي بيعلّم المتغطيين بالملخص
    // وبيتحسب في السقف. بيرجع true لو push خارجي طلع فعلًا.
    private async Task<bool> TrySendAsync(
        User user, Notification representative, List<Notification> live, DateTime now)
    {
        // أسباب الرفض كاملة جوه التطبيق بس: النص المحفوظ على
        // الصف هو الأساس، ولو صف قديم مالوش نص push محفوظ،
        // البديل الآمن لشاشة القفل بيغطيه.
        // شاشة القفل آمنة دايمًا وبلغة صاحب الحساب الحالية من
        // القوالب المركزية: الملخص بالعدد بس، والواحد بصياغة
        // نوعه العامة. عنوان المحفوظ ونصه ما بيطلعوش بره
        // التطبيق أبدًا، حتى لو الإشعار اتأجل لهدوء أو ملخص.
        var lockScreen = live.Count > 1
            ? NotificationTemplates.GroupedSummary(
                live.Count, user.PreferredLanguage)
            : NotificationTemplates.LockScreen(
                representative.Type, user.PreferredLanguage);
        // استثناء الطوابير العددي: نصها المحفوظ أعداد وفئات عامة
        // بس، فبيطلع زي ما هو بدل صياغة القالب العامة.
        var isReviewQueue = representative.Type is
            PushNotificationData.ReviewQueueHakim
            or PushNotificationData.ReviewQueueResearcher;
        var title = isReviewQueue && live.Count == 1
            ? representative.PushTitle ?? lockScreen.Title
            : lockScreen.Title;
        var body = isReviewQueue && live.Count == 1
            ? representative.PushBody ?? lockScreen.Message
            : lockScreen.Message;
        var deviceToken = user.DeviceToken!;

        FcmSendResult result;
        try
        {
            result = await fcmService.SendNotificationAsync(
                deviceToken, title, body,
                PushNotificationData.For(representative, representative.Type ?? "notification"));
        }
        catch (Exception ex)
        {
            // المزوّد رمى بدل ما يرجع نتيجة: دي محاولة فاشلة قابلة
            // للإعادة ومتسجلة، مش استثناء يوقع العامل أو العملية.
            logger.LogWarning(ex,
                "استثناء أثناء إرسال push لإشعار {NotificationId}", representative.Id);
            result = FcmSendResult.Failure(
                "send_exception", ex.Message, isRetryable: true);
        }

        var attemptNumber = representative.PushAttemptCount + 1;

        if (result.Succeeded)
        {
            representative.RecordPushSucceeded(now, result.ProviderMessageId);
            foreach (var covered in live.Where(n => n.Id != representative.Id))
                covered.MarkGroupedIntoSummary();
            await RecordAttemptAsync(representative, attemptNumber,
                NotificationDeliveryOutcome.Succeeded, now, result, null);
            return true;
        }

        if (result.Outcome == FcmSendOutcome.Skipped)
        {
            // الإشعارات اتقفلت أو التوكن مالوش صاحب بين الجدولة
            // والإرسال: ينزل محفوظ وبادج، والمحاولة متسجلة تخطي.
            foreach (var item in live)
                item.MarkPushSuppressed(result.ErrorCode ?? "skipped");
            await RecordAttemptAsync(representative, attemptNumber,
                NotificationDeliveryOutcome.Skipped, now, result, null);
            return false;
        }

        // توكن ميت: يتنضف من كل حساب مسجل عليه عشان ما يفضلش
        // يفشل كل مرة، والإعادة على نفس التوكن مالهاش معنى.
        if (result.IsTokenInvalid)
        {
            var cleared = await userRepository.ClearDeviceTokenFromAllUsersAsync(deviceToken);
            logger.LogInformation(
                "توكن جهاز ميت اتنضف من {Count} حساب بعد فشل إشعار {NotificationId}",
                cleared, representative.Id);
        }

        var willRetry = result.IsRetryable && !result.IsTokenInvalid
            && attemptNumber < MaxPushAttempts;
        if (willRetry)
        {
            var nextRetry = now + BackoffForAttempt(attemptNumber);
            representative.RecordPushFailedWillRetry(
                now, result.ErrorCode, result.ErrorMessage, nextRetry);
            // المتغطيين بالملخص يفضلوا معاه لنفس ميعاد الإعادة،
            // فالملخص يطلع مرة واحدة لما ينجح بدل ما يتفكك.
            foreach (var covered in live.Where(n => n.Id != representative.Id))
                covered.ReschedulePush(nextRetry, "delivery_retry");
            await RecordAttemptAsync(representative, attemptNumber,
                NotificationDeliveryOutcome.Failed, now, result, nextRetry);
        }
        else
        {
            representative.RecordPushFailedFinal(
                now, result.ErrorCode, result.ErrorMessage);
            foreach (var covered in live.Where(n => n.Id != representative.Id))
                covered.MarkPushFailed("delivery_failed");
            await RecordAttemptAsync(representative, attemptNumber,
                NotificationDeliveryOutcome.Failed, now, result, null);
        }
        return false;
    }

    private async Task RecordAttemptAsync(
        Notification notification, int attemptNumber,
        NotificationDeliveryOutcome outcome, DateTime attemptedAtUtc,
        FcmSendResult result, DateTime? nextRetryAtUtc)
    {
        await notificationRepository.AddDeliveryAttemptAsync(
            new NotificationDeliveryAttempt(
                notification.Id, notification.UserId, attemptNumber,
                outcome, attemptedAtUtc, result.ErrorCode,
                result.ErrorMessage, result.ProviderMessageId, nextRetryAtUtc));
    }
}
