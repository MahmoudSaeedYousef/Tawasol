using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// موزّع الإشعارات المؤجلة والمجمعة: كل دقيقة بياخد المستحق،
// يراجع القرار بنفس قواعد المحرك وتفضيلات الحساب الحالية
// (اتشاف؟ انتهى؟ تصنيف اتكتم؟ هدوء المستخدم؟ سقف؟ منافسة؟)
// وبعدين يبعت push واحد لكل مجموعة بدل push لكل حدث. في وضع
// الملخص كل غير الحرج المستحق بيندمج في push ملخص واحد.
// الملخص الواحد بيتحسب push خارجي واحد في سقف الـ10، والصامت
// اللي اتغطى بيه برا الحساب.
public class NotificationDispatchJob(
    INotificationRepository notificationRepository,
    IUserRepository userRepository,
    IFcmService fcmService,
    IUnitOfWork unitOfWork,
    ILogger<NotificationDispatchJob> logger) : IInvocable
{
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
            if (live.Count == 0) continue;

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
                    // أسباب الرفض كاملة جوه التطبيق بس: لو الإشعار
                    // اتأجل لهدوء أو ملخص، اللي بيطلع على شاشة
                    // القفل عام زي الإرسال الفوري بالظبط.
                    var (safeTitle, safeBody) = LockScreenText(representative);
                    var title = live.Count > 1
                        ? $"عندك {live.Count} تحديثات جديدة"
                        : safeTitle;
                    var body = live.Count > 1
                        ? $"آخرها: {safeTitle}. افتح واصل عشان تشوف التفاصيل."
                        : safeBody;

                    await fcmService.SendNotificationAsync(
                        user!.DeviceToken!, title, body,
                        PushNotificationData.For(representative, representative.Type ?? "notification"));

                    representative.MarkPushSent(DateTime.UtcNow);
                    foreach (var covered in live.Where(n => n.Id != representative.Id))
                        covered.MarkGroupedIntoSummary();
                    sentThisRun++;
                    sentPriority = representative.Priority;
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
                "توزيع إشعار {Type} لمستخدم {UserId}: {Outcome} ({Reason}) مجموعة {Count}",
                representative.Type, userId, decision.Outcome, decision.Reason, live.Count);
        }

        await unitOfWork.SaveChangesAsync();
    }

    private static (string Title, string Body) LockScreenText(Notification notification) =>
        notification.Type switch
        {
            PushNotificationData.DonationRejected => (
                "تحديث على تبرعك",
                "فيه تحديث على تبرعك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.CaseRejected => (
                "تحديث على حالتك",
                "فيه تحديث على حالتك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.IdentityRejected => (
                "تحديث على تأكيد الهوية",
                "فيه تحديث على تأكيد هويتك، راجع التفاصيل داخل التطبيق."),
            _ => (notification.Title, notification.Message)
        };
}
