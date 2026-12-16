using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tawasol.Application.BackgroundJobs;
using Tawasol.Application.DTOs.Notifications;
using Tawasol.Application.Features.Notifications;
using Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreferences;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Features.Notifications.Queries.GetNotificationPreferences;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// تفضيلات الإشعارات الحقيقية: تصنيفات وهدوء مخصص وفوري/ملخص على
// الحساب، والمحرك بيحترمها قبل الإرسال وعند الاستحقاق. الحرج
// ما بيُكتمش من التصنيفات، والسويتش العام بيوقف الكل. القاهرة في
// ديسمبر UTC+2.
public class NotificationPreferencesTests
{
    private static readonly DateTime DaytimeUtc = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc); // 12:00 قاهرة
    private static readonly DateTime NightUtc = new(2026, 12, 15, 23, 30, 0, DateTimeKind.Utc); // 01:30 قاهرة

    private static NotificationDecisionInput Input(
        NotificationPriority priority = NotificationPriority.Personal,
        DateTime? nowUtc = null,
        string type = PushNotificationData.DonationVerified) => new()
    {
        Type = type,
        Relation = NotificationRecipientRelation.Donor,
        Priority = priority,
        CaseId = Guid.NewGuid(),
        NowUtc = nowUtc ?? DaytimeUtc
    };

    [Fact]
    public void NewUser_Defaults_AllCategoriesOn_QuietMidnightToEight_Instant()
    {
        var user = new User("مستخدم", "01000000000");
        var dto = NotificationPreferencesDto.From(user);

        Assert.True(dto.Enabled);
        Assert.True(dto.CriticalEnabled);
        Assert.True(dto.PersonalEnabled);
        Assert.True(dto.RemindersEnabled);
        Assert.True(dto.ReviewQueueEnabled);
        Assert.True(dto.GeneralEnabled);
        Assert.Equal(0, dto.QuietStartHour);
        Assert.Equal(8, dto.QuietEndHour);
        Assert.Equal("instant", dto.DeliveryMode);
    }

    [Fact]
    public async Task UpdatePreferences_PersistsOnAccount()
    {
        var user = new User("مستخدم", "01000000000");
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var handler = new UpdateNotificationPreferencesCommandHandler(
            repo.Object, Mock.Of<IUnitOfWork>());

        var result = await handler.Handle(
            new UpdateNotificationPreferencesCommand(user.Id,
                new NotificationPreferencesDto(
                    Enabled: true, CriticalEnabled: true,
                    PersonalEnabled: false, RemindersEnabled: true,
                    ReviewQueueEnabled: false, GeneralEnabled: false,
                    QuietStartHour: 22, QuietEndHour: 7,
                    DeliveryMode: "summary")),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(user.NotificationPersonalEnabled);
        Assert.True(user.NotificationRemindersEnabled);
        Assert.False(user.NotificationReviewQueueEnabled);
        Assert.Equal(22, user.NotificationQuietStartHour);
        Assert.Equal(7, user.NotificationQuietEndHour);
        Assert.Equal(NotificationDeliveryMode.Summary, user.NotificationDeliveryMode);
        Assert.True(result.Data!.CriticalEnabled);
    }

    [Fact]
    public async Task UpdatePreferences_CriticalCannotBeMuted_InvalidValuesRejected()
    {
        var user = new User("مستخدم", "01000000000");
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var handler = new UpdateNotificationPreferencesCommandHandler(
            repo.Object, Mock.Of<IUnitOfWork>());

        NotificationPreferencesDto Dto(bool critical = true, int start = 0, string mode = "instant") =>
            new(true, critical, true, true, true, true, start, 8, mode);

        var critical = await handler.Handle(
            new UpdateNotificationPreferencesCommand(user.Id, Dto(critical: false)),
            CancellationToken.None);
        Assert.False(critical.IsSuccess);

        var hour = await handler.Handle(
            new UpdateNotificationPreferencesCommand(user.Id, Dto(start: 24)),
            CancellationToken.None);
        Assert.False(hour.IsSuccess);

        var mode = await handler.Handle(
            new UpdateNotificationPreferencesCommand(user.Id, Dto(mode: "weekly")),
            CancellationToken.None);
        Assert.False(mode.IsSuccess);
    }

    [Fact]
    public async Task GetPreferences_ReturnsAccountValues()
    {
        var user = new User("مستخدم", "01000000000");
        user.SetNotificationPreferences(true, false, true, true, true, 23, 6,
            NotificationDeliveryMode.Summary);
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var handler = new GetNotificationPreferencesQueryHandler(repo.Object);

        var result = await handler.Handle(
            new GetNotificationPreferencesQuery(user.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Data!.PersonalEnabled);
        Assert.Equal(23, result.Data.QuietStartHour);
        Assert.Equal("summary", result.Data.DeliveryMode);
    }

    [Fact]
    public void CategoryMapping_SameEventDifferentRoleDifferentCategory()
    {
        Assert.Equal(NotificationCategory.Personal, NotificationCategories.For(
            PushNotificationData.CasePublished, NotificationPriority.Personal,
            NotificationRecipientRelation.CaseOwner));
        Assert.Equal(NotificationCategory.ReviewQueue, NotificationCategories.For(
            PushNotificationData.CasePublished, NotificationPriority.Operational,
            NotificationRecipientRelation.Researcher));
        Assert.Equal(NotificationCategory.General, NotificationCategories.For(
            PushNotificationData.CasePublished, NotificationPriority.Social,
            NotificationRecipientRelation.Follower));
        Assert.Equal(NotificationCategory.Reminders, NotificationCategories.For(
            PushNotificationData.PledgeReminder, NotificationPriority.Personal,
            NotificationRecipientRelation.Pledger));
        // التذكير الأخير حرج بأولويته، مش تذكيرات قابلة للكتم.
        Assert.Equal(NotificationCategory.Critical, NotificationCategories.For(
            PushNotificationData.PledgeReminder, NotificationPriority.Critical,
            NotificationRecipientRelation.Pledger));
        Assert.Equal(NotificationCategory.ReviewQueue, NotificationCategories.For(
            PushNotificationData.ReviewQueueHakim, NotificationPriority.Operational,
            NotificationRecipientRelation.Hakim));
        Assert.Equal(NotificationCategory.Personal, NotificationCategories.For(
            PushNotificationData.IdentityRejected, NotificationPriority.Personal,
            NotificationRecipientRelation.CaseOwner));
    }

    [Fact]
    public void MutedCategory_SavedOnly_CriticalExempt_MasterOffStopsCritical()
    {
        var muted = NotificationDecisionEngine.Decide(Input() with
        {
            Category = NotificationCategory.Personal,
            CategoryEnabled = false
        });
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, muted.Outcome);
        Assert.Equal(NotificationDecisionReasons.CategoryMuted, muted.Reason);

        var critical = NotificationDecisionEngine.Decide(
            Input(NotificationPriority.Critical, NightUtc, PushNotificationData.PledgeReminder) with
            {
                Category = NotificationCategory.Critical,
                CategoryEnabled = false,
                ExternalPushSentToday = 10
            });
        Assert.Equal(NotificationDecisionOutcome.PushNow, critical.Outcome);

        var masterOff = NotificationDecisionEngine.Decide(
            Input(NotificationPriority.Critical, NightUtc, PushNotificationData.PledgeReminder) with
            {
                Category = NotificationCategory.Critical,
                NotificationsEnabled = false
            });
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, masterOff.Outcome);
        Assert.Equal(NotificationDecisionReasons.PreferenceOff, masterOff.Reason);
    }

    [Fact]
    public void CustomQuiet_WrapsMidnight_AndCanBeDisabled()
    {
        // هدوء 22 ل7: الساعة 23:00 قاهرة (21:00 UTC) هادية،
        // والاستحقاق 7:00 قاهرة تاني يوم (05:00 UTC).
        var deferred = NotificationDecisionEngine.Decide(
            Input(nowUtc: new DateTime(2026, 12, 15, 21, 0, 0, DateTimeKind.Utc)) with
            {
                QuietStartHour = 22,
                QuietEndHour = 7
            });
        Assert.Equal(NotificationDecisionOutcome.Deferred, deferred.Outcome);
        Assert.Equal(NotificationDecisionReasons.QuietHours, deferred.Reason);
        Assert.Equal(new DateTime(2026, 12, 16, 5, 0, 0, DateTimeKind.Utc),
            deferred.ScheduledForUtc);

        // بداية = نهاية: الهدوء مقفول، فالليل بيبعت عادي.
        var night = NotificationDecisionEngine.Decide(Input(nowUtc: NightUtc) with
        {
            QuietStartHour = 0,
            QuietEndHour = 0
        });
        Assert.Equal(NotificationDecisionOutcome.PushNow, night.Outcome);

        // هدوء جوه اليوم 11 ل13: الضهر هادي وينتهي 13 قاهرة.
        var noon = NotificationDecisionEngine.Decide(Input() with
        {
            QuietStartHour = 11,
            QuietEndHour = 13
        });
        Assert.Equal(NotificationDecisionOutcome.Deferred, noon.Outcome);
        Assert.Equal(new DateTime(2026, 12, 15, 11, 0, 0, DateTimeKind.Utc),
            noon.ScheduledForUtc);
    }

    [Fact]
    public void SummaryMode_GroupsToNextSlot_ExpiryAndCriticalBypass()
    {
        // 12:00 قاهرة: الملخص الجاي 20:00 قاهرة (18:00 UTC).
        var summary = NotificationDecisionEngine.Decide(Input() with
        {
            DeliveryMode = NotificationDeliveryMode.Summary
        });
        Assert.Equal(NotificationDecisionOutcome.Grouped, summary.Outcome);
        Assert.Equal(NotificationDecisionReasons.SummaryMode, summary.Reason);
        Assert.Equal(new DateTime(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc),
            summary.ScheduledForUtc);

        // 21:00 قاهرة: الملخص الجاي بكرة 9:00 قاهرة (07:00 UTC).
        var evening = NotificationDecisionEngine.Decide(
            Input(nowUtc: new DateTime(2026, 12, 15, 19, 0, 0, DateTimeKind.Utc)) with
            {
                DeliveryMode = NotificationDeliveryMode.Summary
            });
        Assert.Equal(new DateTime(2026, 12, 16, 7, 0, 0, DateTimeKind.Utc),
            evening.ScheduledForUtc);

        // صلاحية بتخلص قبل الملخص: فوري بدل ملخص بعد فواته.
        var expiring = NotificationDecisionEngine.Decide(
            Input(type: PushNotificationData.PledgeReminder) with
            {
                Category = NotificationCategory.Reminders,
                DeliveryMode = NotificationDeliveryMode.Summary,
                ExpiresAtUtc = DaytimeUtc.AddHours(2)
            });
        Assert.Equal(NotificationDecisionOutcome.PushNow, expiring.Outcome);

        var critical = NotificationDecisionEngine.Decide(
            Input(NotificationPriority.Critical, NightUtc, PushNotificationData.PledgeReminder) with
            {
                Category = NotificationCategory.Critical,
                DeliveryMode = NotificationDeliveryMode.Summary
            });
        Assert.Equal(NotificationDecisionOutcome.PushNow, critical.Outcome);

        // اجتماعي لغير متابع بيضل صامت حتى في وضع الملخص.
        var social = NotificationDecisionEngine.Decide(
            Input(NotificationPriority.Social, type: PushNotificationData.CasePublished) with
            {
                Category = NotificationCategory.General,
                DeliveryMode = NotificationDeliveryMode.Summary,
                IsExplicitFollower = false
            });
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, social.Outcome);
        Assert.Equal(NotificationDecisionReasons.SocialSilent, social.Reason);
    }

    [Fact]
    public void Dispatch_RechecksCategoryMuteAndCustomQuiet()
    {
        var muted = NotificationDecisionEngine.DecideDispatch(Input() with
        {
            CategoryEnabled = false
        });
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, muted.Outcome);
        Assert.Equal(NotificationDecisionReasons.CategoryMuted, muted.Reason);

        var quiet = NotificationDecisionEngine.DecideDispatch(Input() with
        {
            QuietStartHour = 11,
            QuietEndHour = 13
        });
        Assert.Equal(NotificationDecisionOutcome.Deferred, quiet.Outcome);
        Assert.Equal(new DateTime(2026, 12, 15, 11, 0, 0, DateTimeKind.Utc),
            quiet.ScheduledForUtc);
    }

    [Fact]
    public void ReviewQueuePolicy_RespectsMuteAndCustomQuiet()
    {
        var snapshot = new ReviewQueueSnapshot(
            new[] { ("تبرعات مالية بانتظار المراجعة", ReviewQueuePushPolicy.QueueThreshold) },
            DaytimeUtc);

        Assert.True(ReviewQueuePushPolicy.ShouldPush(
            snapshot, DaytimeUtc, null, 0, 0, 0, 8, categoryEnabled: true));
        Assert.False(ReviewQueuePushPolicy.ShouldPush(
            snapshot, DaytimeUtc, null, 0, 0, 0, 8, categoryEnabled: false));
        // هدوء المستخدم 11 ل13 بيغطي الضهر.
        Assert.False(ReviewQueuePushPolicy.ShouldPush(
            snapshot, DaytimeUtc, null, 0, 0, 11, 13, categoryEnabled: true));
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }

    private sealed class FakeFcm : IFcmService
    {
        public List<(string Title, string Body)> Sent { get; } = new();
        public Task<FcmSendResult> SendNotificationAsync(string deviceToken, string title, string body,
            Dictionary<string, string>? data = null)
        {
            Sent.Add((title, body));
            return Task.FromResult(FcmSendResult.Success("fake"));
        }
    }

    private static Mock<INotificationRepository> EmptyNotifications()
    {
        var repo = new Mock<INotificationRepository>();
        repo.Setup(r => r.GetDecisionContextAsync(
                It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Notification>());
        repo.Setup(r => r.CountExternalPushSentAsync(
                It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        return repo;
    }

    [Fact]
    public async Task Service_ReadsRecipientPreferences_MutedPersonalNeverPushes()
    {
        var user = new User("متبرع", "01000000001");
        user.UpdateDeviceToken("token");
        user.SetNotificationPreferences(true, false, true, true, true, 0, 8,
            NotificationDeliveryMode.Instant);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var fcm = new FakeFcm();
        var service = new SmartNotificationService(
            EmptyNotifications().Object, Mock.Of<IUnitOfWork>(),
            NullLogger<SmartNotificationService>.Instance, users.Object);

        var notification = new Notification(user.Id, "تبرعك اتأكد", "نص");
        var decision = await service.NotifyAsync(notification, "token",
            new NotificationEventContext(
                PushNotificationData.DonationVerified,
                NotificationRecipientRelation.Donor,
                NotificationPriority.Personal));

        Assert.Equal(NotificationDecisionOutcome.SavedOnly, decision.Outcome);
        Assert.Equal(NotificationDecisionReasons.CategoryMuted, decision.Reason);
        Assert.Empty(fcm.Sent);
        Assert.Equal(NotificationPushState.Suppressed, notification.PushState);
        Assert.False(notification.IsRead); // المحفوظ والبادج موجودين
    }

    [Fact]
    public async Task Service_SummaryMode_SchedulesInsteadOfPushing()
    {
        var user = new User("متبرع", "01000000001");
        user.UpdateDeviceToken("token");
        user.SetNotificationPreferences(true, true, true, true, true, 0, 8,
            NotificationDeliveryMode.Summary);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var fcm = new FakeFcm();
        // وقت ثابت الضهر بتوقيت القاهرة عشان الهدوء بالليل ما
        // يغيّرش نتيجة الملخص حسب ساعة تشغيل الاختبار.
        var service = new SmartNotificationService(
            EmptyNotifications().Object, Mock.Of<IUnitOfWork>(),
            NullLogger<SmartNotificationService>.Instance, users.Object,
            new FixedTimeProvider(DaytimeUtc));

        var notification = new Notification(user.Id, "تبرعك اتأكد", "نص");
        var decision = await service.NotifyAsync(notification, "token",
            new NotificationEventContext(
                PushNotificationData.DonationVerified,
                NotificationRecipientRelation.Donor,
                NotificationPriority.Personal));

        Assert.Equal(NotificationDecisionOutcome.Grouped, decision.Outcome);
        Assert.Equal(NotificationDecisionReasons.SummaryMode, decision.Reason);
        Assert.Empty(fcm.Sent);
        Assert.Equal(NotificationPushState.Scheduled, notification.PushState);
        Assert.Equal(new DateTime(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc),
            notification.PushScheduledForUtc);
    }

    private static Notification DueNotification(
        Guid userId, string type, string title, string message,
        NotificationPriority priority = NotificationPriority.Personal)
    {
        var notification = new Notification(userId, title, message, Guid.NewGuid());
        notification.ApplyDecision(
            type, priority, NotificationRecipientRelation.Donor,
            NotificationDecisionEngine.GroupKeyFor(type, notification.CaseId),
            $"{type}:{notification.Id}", null,
            NotificationPushState.Scheduled, DateTime.UtcNow.AddMinutes(-1),
            NotificationDecisionReasons.SummaryMode);
        return notification;
    }

    private static async Task<FakeFcm> RunDispatch(
        User user, List<Notification> due)
    {
        var notifications = new Mock<INotificationRepository>();
        notifications.Setup(r => r.GetDueScheduledAsync(
                It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(due);
        notifications.Setup(r => r.CountExternalPushSentAsync(
                It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var fcm = new FakeFcm();
        var job = new NotificationDispatchJob(
            notifications.Object, users.Object, fcm, Mock.Of<IUnitOfWork>(),
            NullLogger<NotificationDispatchJob>.Instance);
        await job.Invoke();
        return fcm;
    }

    [Fact]
    public async Task Dispatch_SummaryMode_CombinesDifferentTypesIntoOnePush()
    {
        var user = new User("متبرع", "01000000001");
        user.UpdateDeviceToken("token");
        // هدوء مقفول عشان الاختبار ما يعتمدش على ساعة التشغيل.
        user.SetNotificationPreferences(true, true, true, true, true, 0, 0,
            NotificationDeliveryMode.Summary);
        var first = DueNotification(user.Id, PushNotificationData.DonationVerified,
            "تبرعك اتأكد", "نص");
        var second = DueNotification(user.Id, PushNotificationData.DeliveryConfirmed,
            "التسليم تم", "نص");

        var fcm = await RunDispatch(user, new List<Notification> { first, second });

        var push = Assert.Single(fcm.Sent);
        Assert.Contains("2", push.Title);
        Assert.Equal(1, new[] { first, second }
            .Count(n => n.PushState == NotificationPushState.Sent));
        Assert.Equal(1, new[] { first, second }
            .Count(n => n.PushState == NotificationPushState.GroupedIntoSummary));
    }

    [Fact]
    public async Task Dispatch_MutedAfterScheduling_SuppressedWithoutPush()
    {
        var user = new User("متبرع", "01000000001");
        user.UpdateDeviceToken("token");
        user.SetNotificationPreferences(true, false, true, true, true, 0, 0,
            NotificationDeliveryMode.Instant);
        var due = DueNotification(user.Id, PushNotificationData.DonationVerified,
            "تبرعك اتأكد", "نص");

        var fcm = await RunDispatch(user, new List<Notification> { due });

        Assert.Empty(fcm.Sent);
        Assert.Equal(NotificationPushState.Suppressed, due.PushState);
        Assert.Equal(NotificationDecisionReasons.CategoryMuted, due.DecisionReason);
    }

    [Fact]
    public async Task Dispatch_DeferredRejection_LockScreenTextStaysGeneric()
    {
        var user = new User("متبرع", "01000000001");
        user.UpdateDeviceToken("token");
        user.SetNotificationPreferences(true, true, true, true, true, 0, 0,
            NotificationDeliveryMode.Instant);
        var due = DueNotification(user.Id, PushNotificationData.DonationRejected,
            "تم رفض تبرعك", "سبب الرفض: إيصال التحويل مش واضح");

        var fcm = await RunDispatch(user, new List<Notification> { due });

        var push = Assert.Single(fcm.Sent);
        Assert.DoesNotContain("إيصال التحويل مش واضح", push.Title + push.Body);
    }
}
