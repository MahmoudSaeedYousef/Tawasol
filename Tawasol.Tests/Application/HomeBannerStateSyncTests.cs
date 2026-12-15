using Microsoft.EntityFrameworkCore;
using Moq;
using Tawasol.Application.Features.Notifications.Commands.SyncHomeBannerState;
using Tawasol.Application.Features.Notifications.HomeBanner;
using Tawasol.Application.Features.Notifications.Queries.GetHomeBannerState;
using Tawasol.Application.Features.Notifications.Queries.GetMyNotifications;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// مزامنة بانر الرئيسية بين أجهزة نفس الحساب، وهوية الإشعارات
// لقمع تكرار البادج بأمان: نفس الحدث سطح واحد، وحدث مختلف
// ما يتكتمش أبدًا.
public class HomeBannerStateSyncTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private static HomeBannerStateEntryDto Entry(
        string key, string kind, DateTime? snoozedUntil = null, DateTime? updatedAt = null) =>
        new(key, kind, snoozedUntil, updatedAt ?? Now);

    private sealed class Harness : IDisposable
    {
        public AppDbContext Db { get; }
        public SyncHomeBannerStateCommandHandler Sync { get; }
        public GetHomeBannerStateQueryHandler Get { get; }
        public Mock<ICaseUpdateService> Realtime { get; } = new();

        public Harness()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            Db = new AppDbContext(options);
            var repository = new HomeBannerStateRepository(Db);
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken ct) => Db.SaveChangesAsync(ct));
            Sync = new SyncHomeBannerStateCommandHandler(
                repository, uow.Object, Realtime.Object);
            Get = new GetHomeBannerStateQueryHandler(repository);
        }

        public async Task<List<HomeBannerStateEntryDto>> SyncAsync(
            Guid userId, bool migration = false, params HomeBannerStateEntryDto[] entries)
        {
            var result = await Sync.Handle(
                new SyncHomeBannerStateCommand(userId, entries.ToList(), migration),
                CancellationToken.None);
            Assert.True(result.IsSuccess);
            return result.Data!.Entries;
        }

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public async Task SeenDismissSnooze_SyncAcrossDevicesOfSameAccount()
    {
        using var h = new Harness();
        var userId = Guid.NewGuid();
        var until = Now.AddHours(2);

        // جهاز أول: شاف نتيجة، قفل تأكيد، أجّل إثبات، وشاف التعريف.
        await h.SyncAsync(userId, false,
            Entry("result:d1", "seen"),
            Entry("confirm:p1", "dismissed"),
            Entry("proof:p2", "snoozed", until),
            Entry("intro", "seen"));

        // جهاز تاني لنفس الحساب بيقرا نفس الحالة من الباك.
        var otherDevice = await h.Get.Handle(
            new GetHomeBannerStateQuery(userId), CancellationToken.None);
        var entries = otherDevice.Data!.Entries.ToDictionary(e => e.EventKey);
        Assert.Equal("seen", entries["result:d1"].Kind);
        Assert.Equal("dismissed", entries["confirm:p1"].Kind);
        Assert.Equal("snoozed", entries["proof:p2"].Kind);
        Assert.Equal(until, entries["proof:p2"].SnoozedUntilUtc);
        Assert.Equal("seen", entries["intro"].Kind);

        // حساب تاني ما يرثش حاجة.
        var otherAccount = await h.Get.Handle(
            new GetHomeBannerStateQuery(Guid.NewGuid()), CancellationToken.None);
        Assert.Empty(otherAccount.Data!.Entries);
    }

    [Fact]
    public async Task Dismissed_IsFinal_StaleSeenFromAnotherDeviceDoesNotRevive()
    {
        using var h = new Harness();
        var userId = Guid.NewGuid();

        await h.SyncAsync(userId, false, Entry("returned:p1", "dismissed"));
        var after = await h.SyncAsync(userId, false,
            Entry("returned:p1", "seen", updatedAt: Now.AddMinutes(-30)),
            Entry("returned:p1", "snoozed", Now.AddHours(12)));

        Assert.Equal("dismissed", Assert.Single(after).Kind);
    }

    [Fact]
    public async Task ActiveSnooze_BeatsSeen_SoReminderComesBack()
    {
        using var h = new Harness();
        var userId = Guid.NewGuid();
        var until = Now.AddHours(24);

        // تأجيل طلب المراجعة: شيل «اتشاف» وبعدين تأجيل، في دفعة واحدة.
        await h.SyncAsync(userId, false, Entry("request:c1:pending", "seen"));
        var snoozed = await h.SyncAsync(userId, false,
            Entry("request:c1:pending", "cleared"),
            Entry("request:c1:pending", "snoozed", until));
        Assert.Equal("snoozed", Assert.Single(snoozed).Kind);

        // جهاز تاني لسه شايفه «اتشاف» ما يلغيش وعد الرجوع.
        var after = await h.SyncAsync(userId, false,
            Entry("request:c1:pending", "seen"));
        Assert.Equal("snoozed", Assert.Single(after).Kind);
        Assert.Equal(until, after[0].SnoozedUntilUtc);
    }

    [Fact]
    public void SeenAfterSnoozeExpiry_Wins_SeenBeforeDoesNot()
    {
        var userId = Guid.NewGuid();
        var state = new HomeBannerState(
            userId, "request:c1:pending", HomeBannerStateKind.Snoozed,
            Now.AddHours(2), Now);

        // أثناء التأجيل: لا.
        Assert.False(state.TryApply(
            HomeBannerStateKind.Seen, null, Now.AddMinutes(30), Now.AddMinutes(30)));
        Assert.Equal(HomeBannerStateKind.Snoozed, state.Kind);

        // بعد ما التأجيل خلص واتشاف فعلًا: أيوه.
        var afterExpiry = Now.AddHours(3);
        Assert.True(state.TryApply(
            HomeBannerStateKind.Seen, null, afterExpiry, afterExpiry));
        Assert.Equal(HomeBannerStateKind.Seen, state.Kind);
    }

    [Fact]
    public async Task ClearedTombstone_BlocksOlderSeen_NewerSeenWins()
    {
        using var h = new Harness();
        var userId = Guid.NewGuid();

        await h.SyncAsync(userId, false,
            Entry("request:c1:pending", "seen", updatedAt: Now.AddHours(-2)));
        await h.SyncAsync(userId, false,
            Entry("request:c1:pending", "cleared", updatedAt: Now.AddHours(-1)));

        // «اتشاف» قديمة وصلت متأخر من جهاز تاني ما ترجّعش الحالة.
        var stale = await h.SyncAsync(userId, false,
            Entry("request:c1:pending", "seen", updatedAt: Now.AddMinutes(-90)));
        Assert.Equal("cleared", Assert.Single(stale).Kind);

        // و«اتشاف» جديدة بعدها تكسب عادي.
        var fresh = await h.SyncAsync(userId, false,
            Entry("request:c1:pending", "seen"));
        Assert.Equal("seen", Assert.Single(fresh).Kind);
    }

    [Fact]
    public async Task Migration_FillsGapsOnly_NeverOverridesAccountDecision()
    {
        using var h = new Harness();
        var userId = Guid.NewGuid();

        // الجهاز المحدّث وصل الأول وقفل الحدث على الحساب.
        await h.SyncAsync(userId, false, Entry("confirm:p1", "dismissed"));

        // جهاز قديم بيحدّث ويرفع حالته المحلية: بيملأ الفراغ بس.
        var after = await h.SyncAsync(userId, true,
            Entry("confirm:p1", "seen"),
            Entry("result:d9", "seen"));
        var entries = after.ToDictionary(e => e.EventKey);
        Assert.Equal("dismissed", entries["confirm:p1"].Kind);
        Assert.Equal("seen", entries["result:d9"].Kind);
    }

    [Fact]
    public async Task InvalidEntries_Ignored_AndChangeBroadcastsToSameAccount()
    {
        using var h = new Harness();
        var userId = Guid.NewGuid();

        var after = await h.SyncAsync(userId, false,
            Entry("bad key with spaces", "seen"),
            Entry("result:d1", "whatever"),
            Entry("result:d1", "seen"));

        Assert.Equal("seen", Assert.Single(after).Kind);
        h.Realtime.Verify(
            r => r.NotifyHomeBannerStateChangedAsync(userId), Times.Once);

        // دفعة من غير تغيير فعلي ما تبعتش إشارة على الفاضي.
        await h.SyncAsync(userId, false,
            Entry("result:d1", "seen", updatedAt: Now.AddMinutes(-5)));
        h.Realtime.Verify(
            r => r.NotifyHomeBannerStateChangedAsync(userId), Times.Once);
    }

    [Fact]
    public async Task OversizedBatch_Rejected()
    {
        using var h = new Harness();
        var entries = Enumerable.Range(0, HomeBannerStateMapping.MaxEntriesPerSync + 1)
            .Select(i => Entry($"result:d{i}", "seen"))
            .ToList();

        var result = await h.Sync.Handle(
            new SyncHomeBannerStateCommand(Guid.NewGuid(), entries),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void PushData_CarriesStableEventAndSurfaceIdentity()
    {
        var pledgeId = Guid.NewGuid();
        var notification = new Notification(Guid.NewGuid(), "اتقبل تعهدك", "نص");
        notification.SetIdentity(
            PushNotificationData.PledgeAccepted,
            $"{PushNotificationData.PledgeAccepted}:{pledgeId}",
            $"proof:{pledgeId}");

        var data = PushNotificationData.For(
            notification, PushNotificationData.PledgeAccepted);

        Assert.Equal($"pledge_accepted:{pledgeId}", data["eventKey"]);
        Assert.Equal($"proof:{pledgeId}", data["surfaceKey"]);
        Assert.Equal(notification.Id.ToString(), data["notificationId"]);
    }

    [Fact]
    public async Task MyNotifications_CarryIdentity_DifferentEventsStayDistinct()
    {
        var userId = Guid.NewGuid();
        var first = new Notification(userId, "نتيجة", "نص", Guid.NewGuid());
        first.SetIdentity("donation_verified", "donation_verified:d1", "result:d1");
        var second = new Notification(userId, "نتيجة تانية", "نص", first.CaseId);
        second.SetIdentity("donation_verified", "donation_verified:d2", "result:d2");
        var legacy = new Notification(userId, "قديم", "نص");

        var repo = new Mock<INotificationRepository>();
        repo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Notification> { first, second, legacy });
        var handler = new GetMyNotificationsQueryHandler(repo.Object);

        var result = await handler.Handle(
            new GetMyNotificationsQuery(userId), CancellationToken.None);
        var dtos = result.Data!.ToList();

        // واقعتين على نفس الحالة بهويتين مختلفتين: قمع واحدة
        // بمفتاح سطحها ما يمسش التانية، والقديم من غير هوية
        // بيفضل من غير قمع تخميني.
        Assert.Equal("result:d1", dtos[0].SurfaceKey);
        Assert.Equal("result:d2", dtos[1].SurfaceKey);
        Assert.NotEqual(dtos[0].EventKey, dtos[1].EventKey);
        Assert.Null(dtos[2].EventKey);
        Assert.Null(dtos[2].SurfaceKey);
    }

    [Fact]
    public void ToDto_marks_naive_database_times_as_utc()
    {
        // اللي راجع من قاعدة البيانات Kind بتاعه Unspecified، فمن
        // غير تعليم UTC بيتبعت من غير Z والموبايل يقراه بتوقيت
        // الجهاز: تأجيل الساعتين يبان منتهي والكارت يرجع فوراً.
        var state = new HomeBannerState(
            Guid.NewGuid(), "confirm:p1", HomeBannerStateKind.Snoozed,
            new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Unspecified),
            new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Unspecified));

        var dto = HomeBannerStateMapping.ToDto(state);

        Assert.Equal(DateTimeKind.Utc, dto.SnoozedUntilUtc!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, dto.UpdatedAtUtc.Kind);
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0), dto.SnoozedUntilUtc.Value);
    }
}
