using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications;

/// <summary>
/// تطبيق قرار المحرك على مسارات الإرسال الحالية من غير كسر عقودها:
/// الإشعار المحفوظ زي ما هو، والقرار بيحكم الـpush الخارجي بس.
/// القرار وحالته بيتحفظوا على صف الإشعار نفسه، فالتأجيل والتجميع
/// بيكملوا من الموزّع حتى لو العملية اتعادت أو السيرفر قام.
/// </summary>
public class SmartNotificationService(
    INotificationRepository notificationRepository,
    IFcmService fcmService,
    IUnitOfWork unitOfWork,
    ILogger<SmartNotificationService> logger,
    // اختياري عشان اختبارات البناء اليدوي القديمة، وDI بيحقنه في
    // التشغيل: تفضيلات المستلم بتتقرا من حسابه هنا، مش من المتصل،
    // عشان أي مسار جديد ما يقدرش ينسى فحصها.
    IUserRepository? userRepository = null) : ISmartNotificationService
{
    // نافذة منع تكرار نفس الحدث بصفتين: الوصولين بيحصلوا مع بعض
    // عمليًا، فالساعة كفاية ومش بتمنع حدث جديد شبهه بعدين.
    private static readonly TimeSpan SameEventWindow = TimeSpan.FromHours(1);

    // قرارات نفس الـscope: بتغطي اللي لسه ما اتحفظش أو اتحفظ جوه
    // ترانزاكشن لسه ما اتقفلتش، زي تسليمات متعددة لنفس المتعهد.
    private readonly List<ScopedDelivery> _scoped = new();

    public async Task<NotificationDecision> NotifyAsync(
        Notification notification,
        string? deviceToken,
        NotificationEventContext context,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var groupKey = NotificationDecisionEngine.GroupKeyFor(context.Type, notification.CaseId);
        var eventKey = context.EventKey ?? groupKey;

        var recipient = await LoadRecipientAsync(notification.UserId, ct);
        var category = NotificationCategories.For(
            context.Type, context.Priority, context.Relation);

        var history = await LoadHistoryAsync(notification, now, ct);
        var (dayStart, dayEnd) = NotificationDecisionEngine.CairoDayBoundsUtc(now);
        var externalSentToday = await CountExternalSentTodayAsync(
            notification.UserId, dayStart, dayEnd, ct);

        var sameEventOtherRole = history
            .Where(h => h.EventKey == eventKey
                && h.Relation != context.Relation
                && h.CreatedAt >= now - SameEventWindow
                && h.PushState != NotificationPushState.Cancelled)
            .OrderByDescending(h => h.Priority)
            .FirstOrDefault();

        var pendingSameGroup = history
            .Where(h => h.GroupKey == groupKey && h.PushState == NotificationPushState.Scheduled)
            .ToList();

        var input = new NotificationDecisionInput
        {
            Type = context.Type,
            Relation = context.Relation,
            Priority = context.Priority,
            CaseId = notification.CaseId,
            NowUtc = now,
            ExpiresAtUtc = context.ExpiresAtUtc,
            AlreadySeen = context.AlreadySeen || notification.IsRead,
            IsStale = context.IsStale,
            // قيمة الحساب تكسب قيمة المتصل لو الحساب اتقرا.
            NotificationsEnabled = recipient?.NotificationsEnabled
                ?? context.NotificationsEnabled,
            Category = category,
            CategoryEnabled = recipient?.IsNotificationCategoryEnabled(category) ?? true,
            QuietStartHour = recipient?.NotificationQuietStartHour
                ?? NotificationDecisionEngine.QuietStartHourCairo,
            QuietEndHour = recipient?.NotificationQuietEndHour
                ?? NotificationDecisionEngine.QuietEndHourCairo,
            DeliveryMode = recipient?.NotificationDeliveryMode
                ?? NotificationDeliveryMode.Instant,
            HasDeviceToken = !string.IsNullOrEmpty(deviceToken),
            IsExplicitFollower = context.IsExplicitFollower,
            // السقف على الخارجي بس: الصامت بيتحسب هنا للعرض في
            // المدخلات لكن المحرك ما بيستخدموش في السقف.
            ExternalPushSentToday = externalSentToday,
            SilentDeliveredToday = history.Count(h =>
                h.CreatedAt >= dayStart && h.CreatedAt < dayEnd
                && h.PushState != NotificationPushState.Sent),
            HasPendingHigherPriority = history.Any(h =>
                h.PushState == NotificationPushState.Scheduled
                && h.Priority > context.Priority && !h.IsRead),
            RecentHigherPriorityPushAtUtc = history
                .Where(h => h.Priority > context.Priority && h.PushSentAtUtc.HasValue)
                .Select(h => h.PushSentAtUtc)
                .Max(),
            PendingSameGroupCount = pendingSameGroup.Count,
            PendingSameGroupScheduledForUtc = pendingSameGroup
                .Select(h => h.PushScheduledForUtc)
                .Where(t => t.HasValue)
                .Min(),
            RecentSameGroupPushAtUtc = history
                .Where(h => h.GroupKey == groupKey && h.PushSentAtUtc.HasValue)
                .Select(h => h.PushSentAtUtc)
                .Max(),
            OperationalQueueCount = history.Count(h =>
                h.PushState == NotificationPushState.Scheduled
                && h.Priority == NotificationPriority.Operational) + 1,
            ExistingSameEventPriority = sameEventOtherRole?.Priority,
            ExistingSameEventRelation = sameEventOtherRole?.Relation,
            ExistingSameEventPushSent = sameEventOtherRole?.PushState == NotificationPushState.Sent
        };

        var decision = NotificationDecisionEngine.Decide(input);

        var pushState = decision.Outcome switch
        {
            // قبل الإرسال الفعلي بيتحفظ مجدول مستحق دلوقتي: لو
            // العملية وقعت في النص الموزّع يبعت بدل ما يضيع.
            NotificationDecisionOutcome.PushNow => NotificationPushState.Scheduled,
            NotificationDecisionOutcome.Deferred => NotificationPushState.Scheduled,
            NotificationDecisionOutcome.Grouped => NotificationPushState.Scheduled,
            NotificationDecisionOutcome.SavedOnly => NotificationPushState.Suppressed,
            _ => NotificationPushState.Cancelled
        };
        var scheduledFor = decision.Outcome == NotificationDecisionOutcome.PushNow
            ? now
            : decision.ScheduledForUtc;

        notification.ApplyDecision(
            context.Type, context.Priority, context.Relation,
            groupKey, eventKey, context.ExpiresAtUtc,
            pushState, scheduledFor, decision.Reason);

        // نسخة مكررة بصفة تانية: ما تزودش البادج، الحدث وصل مرة.
        if (decision.Reason == NotificationDecisionReasons.DuplicateSameEventOtherRole)
            notification.MarkAsRead();

        if (decision.SupersedeExistingSameEvent)
            SupersedeSilentCopies(history, eventKey, context.Relation, now);

        // حفظ القرار على الصف: جوه ترانزاكشن المتصل بيبقى جزء
        // منها، وبعد حفظ سابق بيقفل الحالة بدل ما تضيع.
        await unitOfWork.SaveChangesAsync(ct);

        logger.LogInformation(
            "قرار إشعار {Type} لمستخدم {UserId}: {Outcome} ({Reason}) أولوية {Priority} علاقة {Relation}",
            context.Type, notification.UserId, decision.Outcome, decision.Reason,
            context.Priority, context.Relation);

        if (decision.Outcome == NotificationDecisionOutcome.PushNow
            && !string.IsNullOrEmpty(deviceToken))
        {
            // شاشة القفل بصياغة عامة آمنة من النوع واللغة بس: عنوان
            // ونص المحفوظ فيهم تفاصيل (مبلغ، سبب، اسم حالة) ما تطلعش
            // بره التطبيق. التفاصيل مستنية صاحبها جوه قائمة إشعاراته.
            var lockScreen = NotificationTemplates.LockScreen(
                context.Type,
                context.Language ?? recipient?.PreferredLanguage);
            await fcmService.SendNotificationAsync(
                deviceToken, lockScreen.Title, lockScreen.Message,
                PushNotificationData.For(notification, context.Type));
            notification.MarkPushSent(DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(ct);
        }

        _scoped.Add(new ScopedDelivery(
            notification.Id, notification.UserId, eventKey, groupKey,
            context.Relation, context.Priority, notification.PushState,
            notification.PushScheduledForUtc, notification.PushSentAtUtc,
            notification.CreatedAt, notification.IsRead));

        return decision;
    }

    private async Task<User?> LoadRecipientAsync(Guid userId, CancellationToken ct)
    {
        if (userRepository is null) return null;
        try
        {
            return await userRepository.GetByIdAsync(userId, ct);
        }
        catch (Exception ex)
        {
            // قراءة التفضيلات وقعت: بنكمل بالافتراضيات وقيمة
            // المتصل للسويتش العام، وFcmService بيقفل الإرسال لو
            // ما قدرش يقرا السويتش بنفسه.
            logger.LogWarning(ex, "تعذر قراءة تفضيلات إشعارات مستخدم {UserId}", userId);
            return null;
        }
    }

    private async Task<List<HistoryItem>> LoadHistoryAsync(
        Notification notification, DateTime now, CancellationToken ct)
    {
        var items = new List<HistoryItem>();
        try
        {
            var rows = await notificationRepository.GetDecisionContextAsync(
                notification.UserId, now.AddHours(-2), ct);
            items.AddRange(rows
                .Where(r => r.Id != notification.Id)
                .Select(r => new HistoryItem(
                    r.Id, r.EventKey, r.GroupKey, r.RecipientRelation, r.Priority,
                    r.PushState, r.PushScheduledForUtc, r.PushSentAtUtc,
                    r.CreatedAt, r.IsRead, r)));
        }
        catch (Exception ex)
        {
            // سياق ناقص أحسن من عملية مالية تقع عشان إشعار.
            logger.LogWarning(ex, "تعذر قراءة سياق قرار الإشعارات لمستخدم {UserId}", notification.UserId);
        }

        var knownIds = items.Select(i => i.Id).ToHashSet();
        items.AddRange(_scoped
            .Where(s => s.UserId == notification.UserId && !knownIds.Contains(s.Id))
            .Select(s => new HistoryItem(
                s.Id, s.EventKey, s.GroupKey, s.Relation, s.Priority,
                s.PushState, s.PushScheduledForUtc, s.PushSentAtUtc,
                s.CreatedAt, s.IsRead, null)));
        return items;
    }

    private async Task<int> CountExternalSentTodayAsync(
        Guid userId, DateTime dayStart, DateTime dayEnd, CancellationToken ct)
    {
        try
        {
            var fromDb = await notificationRepository.CountExternalPushSentAsync(
                userId, dayStart, dayEnd, ct);
            // اللي اتبعت في نفس الـscope ولسه مش باين في الاستعلام.
            var scopedOnly = _scoped.Count(s => s.UserId == userId
                && s.PushState == NotificationPushState.Sent
                && s.PushSentAtUtc >= dayStart && s.PushSentAtUtc < dayEnd);
            return Math.Max(fromDb, scopedOnly);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر عدّ push اليوم لمستخدم {UserId}", userId);
            return 0;
        }
    }

    private void SupersedeSilentCopies(
        List<HistoryItem> history, string eventKey,
        NotificationRecipientRelation winningRelation, DateTime now)
    {
        foreach (var item in history.Where(h =>
            h.EventKey == eventKey
            && h.Relation != winningRelation
            && h.CreatedAt >= now - SameEventWindow
            && h.PushState != NotificationPushState.Sent
            && h.PushState != NotificationPushState.Cancelled))
        {
            item.Row?.Supersede(NotificationDecisionReasons.SupersededByHigherPriority);
        }
        _scoped.RemoveAll(s => s.EventKey == eventKey && s.Relation != winningRelation);
    }

    private sealed record ScopedDelivery(
        Guid Id, Guid UserId, string EventKey, string GroupKey,
        NotificationRecipientRelation Relation, NotificationPriority Priority,
        NotificationPushState PushState, DateTime? PushScheduledForUtc,
        DateTime? PushSentAtUtc, DateTime CreatedAt, bool IsRead);

    private sealed record HistoryItem(
        Guid Id, string? EventKey, string? GroupKey,
        NotificationRecipientRelation Relation, NotificationPriority Priority,
        NotificationPushState PushState, DateTime? PushScheduledForUtc,
        DateTime? PushSentAtUtc, DateTime CreatedAt, bool IsRead,
        Notification? Row);
}
