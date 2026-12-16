using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Tawasol.Application.Features.Notifications;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// قواعد محرك قرار الإشعارات: حدث ومستلم وسياق يدخلوا،
// وقناة وتوقيت يطلعوا. القاهرة في ديسمبر UTC+2، فالهدوء
// 00:00-08:00 قاهرة هو 22:00-06:00 UTC.
public class NotificationDecisionEngineTests
{
    private static readonly Guid CaseId = Guid.NewGuid();
    private static readonly DateTime DaytimeUtc = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime QuietUtc = new(2026, 12, 15, 23, 30, 0, DateTimeKind.Utc);

    private static NotificationDecisionInput Input(
        NotificationPriority priority = NotificationPriority.Personal,
        NotificationRecipientRelation relation = NotificationRecipientRelation.Donor,
        DateTime? nowUtc = null,
        string type = PushNotificationData.DonationVerified) => new()
    {
        Type = type,
        Relation = relation,
        Priority = priority,
        CaseId = CaseId,
        NowUtc = nowUtc ?? DaytimeUtc
    };

    [Fact]
    public void Personal_Daytime_PushesNow()
    {
        var decision = NotificationDecisionEngine.Decide(Input());
        Assert.Equal(NotificationDecisionOutcome.PushNow, decision.Outcome);
    }

    [Fact]
    public void Personal_QuietHours_DeferredToEightCairo()
    {
        var decision = NotificationDecisionEngine.Decide(Input(nowUtc: QuietUtc));
        Assert.Equal(NotificationDecisionOutcome.Deferred, decision.Outcome);
        Assert.Equal(NotificationDecisionReasons.QuietHours, decision.Reason);
        // 08:00 قاهرة 16 ديسمبر = 06:00 UTC
        Assert.Equal(new DateTime(2026, 12, 16, 6, 0, 0, DateTimeKind.Utc), decision.ScheduledForUtc);
    }

    [Fact]
    public void Critical_BreaksQuietAndCap()
    {
        var decision = NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Critical, NotificationRecipientRelation.Pledger, QuietUtc,
            PushNotificationData.PledgeReminder) with { ExternalPushSentToday = 25 });
        Assert.Equal(NotificationDecisionOutcome.PushNow, decision.Outcome);
    }

    [Fact]
    public void Cap_CountsExternalPushOnly_SilentNeverCounts()
    {
        // 50 صامت و9 خارجي: لسه فيه مكان، الصامت برا الحساب.
        var underCap = NotificationDecisionEngine.Decide(Input() with
        {
            ExternalPushSentToday = 9,
            SilentDeliveredToday = 50
        });
        Assert.Equal(NotificationDecisionOutcome.PushNow, underCap.Outcome);

        // 10 خارجي: السقف اتقفل حتى لو الصامت صفر.
        var atCap = NotificationDecisionEngine.Decide(Input() with
        {
            ExternalPushSentToday = 10,
            SilentDeliveredToday = 0
        });
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, atCap.Outcome);
        Assert.Equal(NotificationDecisionReasons.DailyCap, atCap.Reason);
    }

    [Fact]
    public async Task RepositoryCapCount_IgnoresSilentNotifications()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AppDbContext(options);
        var userId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        for (var i = 0; i < 15; i++)
        {
            var silent = new Notification(userId, "صامت", "نص", CaseId);
            silent.ApplyDecision("social", NotificationPriority.Social,
                NotificationRecipientRelation.Follower, "g", $"e{i}", null,
                NotificationPushState.Suppressed, null, "social_silent");
            db.Notifications.Add(silent);
        }
        for (var i = 0; i < 3; i++)
        {
            var sent = new Notification(userId, "خارجي", "نص", CaseId);
            sent.ApplyDecision("donation_verified", NotificationPriority.Personal,
                NotificationRecipientRelation.Donor, "g", $"s{i}", null,
                NotificationPushState.Scheduled, now, "immediate");
            sent.MarkPushSent(now);
            db.Notifications.Add(sent);
        }
        await db.SaveChangesAsync();

        var repo = new NotificationRepository(db);
        var count = await repo.CountExternalPushSentAsync(
            userId, now.AddHours(-1), now.AddHours(1));
        Assert.Equal(3, count);
    }

    [Fact]
    public void SameEvent_TwoRoles_HigherPriorityWins_LowerCancelled()
    {
        // وصل كصاحب حالة (شخصي) وبيوصل تاني كمستخدم عادي (تشغيلي):
        // التاني يتلغي، يوصل واحد بس.
        var duplicate = NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Operational, NotificationRecipientRelation.Follower,
            type: PushNotificationData.CasePublished) with
        {
            ExistingSameEventPriority = NotificationPriority.Personal,
            ExistingSameEventRelation = NotificationRecipientRelation.CaseOwner,
            ExistingSameEventPushSent = false
        });
        Assert.Equal(NotificationDecisionOutcome.Cancelled, duplicate.Outcome);
        Assert.Equal(NotificationDecisionReasons.DuplicateSameEventOtherRole, duplicate.Reason);
    }

    [Fact]
    public void SameEvent_SilentLowerFirst_HigherRolePushesAndSupersedes()
    {
        // وصل صامت بصفة أقل، وبعدين بصفة صاحب الحالة الأعلى:
        // الأعلى يطلع push والصامت يتشال، فيوصل واحد بس.
        var decision = NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Personal, NotificationRecipientRelation.CaseOwner,
            type: PushNotificationData.CasePublished) with
        {
            ExistingSameEventPriority = NotificationPriority.Operational,
            ExistingSameEventRelation = NotificationRecipientRelation.Follower,
            ExistingSameEventPushSent = false
        });
        Assert.Equal(NotificationDecisionOutcome.PushNow, decision.Outcome);
        Assert.True(decision.SupersedeExistingSameEvent);
    }

    [Fact]
    public void SameEvent_AlreadyPushed_NeverPushesTwice()
    {
        var decision = NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Personal, NotificationRecipientRelation.CaseOwner) with
        {
            ExistingSameEventPriority = NotificationPriority.Operational,
            ExistingSameEventRelation = NotificationRecipientRelation.Follower,
            ExistingSameEventPushSent = true
        });
        Assert.Equal(NotificationDecisionOutcome.Cancelled, decision.Outcome);
    }

    [Fact]
    public async Task Service_SameEventTwoRoles_OnlyOnePushAndSilentSuperseded()
    {
        var userId = Guid.NewGuid();
        var repo = new FakeNotificationRepository();
        // وقت ثابت الضهر بتوقيت القاهرة: الاختبار ما يعتمدش على
        // ساعة تشغيل الـCI، لأن الهدوء بالليل بيأجل الـpush صح.
        var service = new SmartNotificationService(
            repo, new FakeUnitOfWork(), NullLogger<SmartNotificationService>.Instance,
            timeProvider: new FixedTimeProvider(DaytimeUtc));

        // الأول بصفة تشغيلية: صامت مجمع، مفيش push.
        var silent = new Notification(userId, "اتنشرت", "نص", CaseId);
        repo.Items.Add(silent);
        var first = await service.NotifyAsync(silent, "token", new NotificationEventContext(
            PushNotificationData.CasePublished, NotificationRecipientRelation.Hakim,
            NotificationPriority.Operational, EventKey: $"case_published:{CaseId}"));
        Assert.Equal(NotificationDecisionOutcome.Grouped, first.Outcome);

        // نفس الحدث بصفة صاحب الحالة: push واحد في الـoutbox، والصامت اتشال.
        var owner = new Notification(userId, "حالتك اتنشرت", "نص", CaseId);
        repo.Items.Add(owner);
        var second = await service.NotifyAsync(owner, "token", new NotificationEventContext(
            PushNotificationData.CasePublished, NotificationRecipientRelation.CaseOwner,
            NotificationPriority.Personal, EventKey: $"case_published:{CaseId}"));
        Assert.Equal(NotificationDecisionOutcome.PushNow, second.Outcome);
        Assert.True(silent.IsRead);
        Assert.Equal(NotificationPushState.Cancelled, silent.PushState);
        // الـoutbox: مفيش إرسال جوه العملية، الصف مجدول مستحق
        // والعامل الخلفي بيبعت بعد الحفظ بس.
        Assert.Equal(NotificationPushState.Scheduled, owner.PushState);
        Assert.Equal(DaytimeUtc, owner.PushScheduledForUtc);
        Assert.Equal(0, owner.PushAttemptCount);

        // ولو وصل تالت بصفة عادية بعد الـpush: يتلغي من غير push.
        var third = new Notification(userId, "اتنشرت", "نص", CaseId);
        repo.Items.Add(third);
        var thirdDecision = await service.NotifyAsync(third, "token", new NotificationEventContext(
            PushNotificationData.CasePublished, NotificationRecipientRelation.Follower,
            NotificationPriority.Social, EventKey: $"case_published:{CaseId}",
            IsExplicitFollower: true));
        Assert.Equal(NotificationDecisionOutcome.Cancelled, thirdDecision.Outcome);
        Assert.True(third.IsRead);
    }

    [Fact]
    public void Competition_OperationalLosesToPendingHigher_PersonalDoesNot()
    {
        var operational = NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Operational, NotificationRecipientRelation.Hakim) with
        { HasPendingHigherPriority = true });
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, operational.Outcome);
        Assert.Equal(NotificationDecisionReasons.Competition, operational.Reason);

        var personal = NotificationDecisionEngine.Decide(Input() with
        { HasPendingHigherPriority = true });
        Assert.Equal(NotificationDecisionOutcome.PushNow, personal.Outcome);
    }

    [Fact]
    public void Grouping_SameTypeAndCaseWithinWindow_Grouped()
    {
        var recentPush = DaytimeUtc.AddMinutes(-5);
        var decision = NotificationDecisionEngine.Decide(Input(
            type: PushNotificationData.DeliveryConfirmed) with
        { RecentSameGroupPushAtUtc = recentPush });
        Assert.Equal(NotificationDecisionOutcome.Grouped, decision.Outcome);
        Assert.Equal(recentPush + NotificationDecisionEngine.GroupWindow, decision.ScheduledForUtc);

        var pending = NotificationDecisionEngine.Decide(Input(
            type: PushNotificationData.DeliveryConfirmed) with
        {
            PendingSameGroupCount = 2,
            PendingSameGroupScheduledForUtc = DaytimeUtc.AddMinutes(10)
        });
        Assert.Equal(NotificationDecisionOutcome.Grouped, pending.Outcome);
        Assert.Equal(DaytimeUtc.AddMinutes(10), pending.ScheduledForUtc);
    }

    [Fact]
    public void Operational_SavedAndGrouped_QueueEscalates()
    {
        var single = NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Operational, NotificationRecipientRelation.Researcher,
            type: PushNotificationData.CasePublished) with { OperationalQueueCount = 1 });
        Assert.Equal(NotificationDecisionOutcome.Grouped, single.Outcome);
        Assert.Equal(DaytimeUtc + NotificationDecisionEngine.OperationalGroupDelay,
            single.ScheduledForUtc);

        var queued = NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Operational, NotificationRecipientRelation.Hakim,
            type: PushNotificationData.CasePublished) with { OperationalQueueCount = 3 });
        Assert.Equal(NotificationDecisionOutcome.Grouped, queued.Outcome);
        Assert.Equal(DaytimeUtc.AddMinutes(1), queued.ScheduledForUtc);
    }

    [Fact]
    public void SocialAndNoiseAndGuest_StaySilent()
    {
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Social, NotificationRecipientRelation.Follower)).Outcome);
        Assert.Equal(NotificationDecisionOutcome.Grouped, NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Social, NotificationRecipientRelation.Follower) with
            { IsExplicitFollower = true }).Outcome);
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Noise, NotificationRecipientRelation.Follower)).Outcome);
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, NotificationDecisionEngine.Decide(Input(
            NotificationPriority.Personal, NotificationRecipientRelation.Guest)).Outcome);
        Assert.Equal(NotificationDecisionOutcome.SavedOnly, NotificationDecisionEngine.Decide(Input() with
            { NotificationsEnabled = false }).Outcome);
    }

    [Fact]
    public void SeenExpiredStale_Cancelled()
    {
        Assert.Equal(NotificationDecisionOutcome.Cancelled,
            NotificationDecisionEngine.Decide(Input() with { AlreadySeen = true }).Outcome);
        Assert.Equal(NotificationDecisionOutcome.Cancelled,
            NotificationDecisionEngine.Decide(Input() with { IsStale = true }).Outcome);
        Assert.Equal(NotificationDecisionOutcome.Cancelled,
            NotificationDecisionEngine.Decide(Input() with
                { ExpiresAtUtc = DaytimeUtc.AddMinutes(-1) }).Outcome);
    }

    [Fact]
    public void DefaultPriority_RelationAndFinalReminder()
    {
        Assert.Equal(NotificationPriority.Critical, NotificationDecisionEngine.DefaultPriority(
            PushNotificationData.PledgeReminder, NotificationRecipientRelation.Pledger, true));
        Assert.Equal(NotificationPriority.Personal, NotificationDecisionEngine.DefaultPriority(
            PushNotificationData.PledgeReminder, NotificationRecipientRelation.Pledger));
        Assert.Equal(NotificationPriority.Operational, NotificationDecisionEngine.DefaultPriority(
            PushNotificationData.CasePublished, NotificationRecipientRelation.Researcher));
        Assert.Equal(NotificationPriority.Personal, NotificationDecisionEngine.DefaultPriority(
            PushNotificationData.CasePublished, NotificationRecipientRelation.CaseOwner));
    }

    [Fact]
    public void Dispatch_RechecksQuietCapSeenAndCompetition()
    {
        Assert.Equal(NotificationDecisionOutcome.PushNow,
            NotificationDecisionEngine.DecideDispatch(Input() with { GroupCount = 3 }).Outcome);
        Assert.Equal(NotificationDecisionReasons.DueSummary,
            NotificationDecisionEngine.DecideDispatch(Input() with { GroupCount = 3 }).Reason);
        Assert.Equal(NotificationDecisionOutcome.SavedOnly,
            NotificationDecisionEngine.DecideDispatch(Input() with
                { ExternalPushSentToday = 10, SilentDeliveredToday = 99 }).Outcome);
        Assert.Equal(NotificationDecisionOutcome.Deferred,
            NotificationDecisionEngine.DecideDispatch(Input(nowUtc: QuietUtc)).Outcome);
        Assert.Equal(NotificationDecisionOutcome.Cancelled,
            NotificationDecisionEngine.DecideDispatch(Input() with { AlreadySeen = true }).Outcome);
        var competition = NotificationDecisionEngine.DecideDispatch(Input() with
            { CompetingHigherPriorityDue = true });
        Assert.Equal(NotificationDecisionOutcome.Deferred, competition.Outcome);
        Assert.Equal(DaytimeUtc + NotificationDecisionEngine.CompetitionWindow,
            competition.ScheduledForUtc);
    }

    [Fact]
    public void CairoDayBounds_ResetAtCairoMidnight()
    {
        var (start, end) = NotificationDecisionEngine.CairoDayBoundsUtc(DaytimeUtc);
        Assert.Equal(new DateTime(2026, 12, 14, 22, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc), end);
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        public List<Notification> Items { get; } = new();

        public Task<Notification?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Items.FirstOrDefault(n => n.Id == id));

        public Task<IEnumerable<Notification>> GetByUserIdAsync(Guid userId, CancellationToken ct = default) =>
            Task.FromResult<IEnumerable<Notification>>(Items.Where(n => n.UserId == userId));

        public Task AddAsync(Notification notification, CancellationToken ct = default)
        {
            Items.Add(notification);
            return Task.CompletedTask;
        }

        public Task<Notification?> GetLatestUnreadByTitleAsync(
            Guid userId, string title, CancellationToken ct = default) =>
            Task.FromResult(Items
                .Where(n => n.UserId == userId && !n.IsRead && n.Title == title)
                .OrderByDescending(n => n.CreatedAt)
                .FirstOrDefault());

        public Task<List<Notification>> GetDecisionContextAsync(
            Guid userId, DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult(Items.Where(n => n.UserId == userId).ToList());

        public Task<int> CountExternalPushSentAsync(
            Guid userId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default) =>
            Task.FromResult(Items.Count(n => n.UserId == userId
                && n.PushState == NotificationPushState.Sent
                && n.PushSentAtUtc >= fromUtc && n.PushSentAtUtc < toUtc));

        public Task<List<Notification>> GetDueScheduledAsync(
            DateTime nowUtc, int take, CancellationToken ct = default) =>
            Task.FromResult(Items
                .Where(n => n.PushState == NotificationPushState.Scheduled
                    && n.PushScheduledForUtc <= nowUtc)
                .Take(take).ToList());

        public List<NotificationDeliveryAttempt> Attempts { get; } = new();

        public Task AddDeliveryAttemptAsync(
            NotificationDeliveryAttempt attempt, CancellationToken ct = default)
        {
            Attempts.Add(attempt);
            return Task.CompletedTask;
        }

        public Task<List<NotificationDeliveryAttempt>> GetDeliveryAttemptsAsync(
            Guid notificationId, CancellationToken ct = default) =>
            Task.FromResult(Attempts.Where(a => a.NotificationId == notificationId).ToList());
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
        public Task BeginTransactionAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task CommitTransactionAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task RollbackTransactionAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void Dispose() { }
    }
}
