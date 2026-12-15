using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tawasol.Application.BackgroundJobs;
using Tawasol.Application.Features.Donations.Commands.RejectDonation;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// الـoutbox وقياس التسليم: الإرسال من العامل الخلفي بس بعد
// الحفظ، كل محاولة متسجلة بنتيجتها وسببها، الإعادة بحدود
// وتراجع، التوكن الميت بيتنضف، وفشل البث ما يبوظش عملية نجحت.
public class NotificationOutboxDeliveryTests
{
    private sealed class Harness
    {
        public User User { get; } = new("مستخدم", "01000000010");
        public List<Notification> Items { get; } = new();
        public List<NotificationDeliveryAttempt> Attempts { get; } = new();
        public List<User> Users { get; } = new();
        public Queue<Func<FcmSendResult>> FcmResults { get; } = new();
        public List<(string Title, string Body)> SentPushes { get; } = new();

        public Harness()
        {
            User.UpdateDeviceToken("token-1");
            Users.Add(User);
        }

        public Notification Due(
            NotificationPriority priority = NotificationPriority.Critical,
            string groupKey = "donation_verified:-")
        {
            var notification = new Notification(User.Id, "عنوان محفوظ", "نص محفوظ فيه تفاصيل");
            notification.ApplyDecision(
                PushNotificationData.DonationVerified, priority,
                NotificationRecipientRelation.Donor, groupKey,
                $"event:{notification.Id}", null,
                NotificationPushState.Scheduled,
                DateTime.UtcNow.AddMinutes(-1), "immediate",
                "عنوان عام", "نص عام لشاشة القفل");
            Items.Add(notification);
            return notification;
        }

        public NotificationDispatchJob Build()
        {
            var notifications = new Mock<INotificationRepository>();
            notifications.Setup(r => r.GetDueScheduledAsync(
                    It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((DateTime now, int take, CancellationToken _) => Items
                    .Where(n => n.PushState == NotificationPushState.Scheduled
                        && n.PushScheduledForUtc <= now)
                    .Take(take).ToList());
            notifications.Setup(r => r.CountExternalPushSentAsync(
                    It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(0);
            notifications.Setup(r => r.AddDeliveryAttemptAsync(
                    It.IsAny<NotificationDeliveryAttempt>(), It.IsAny<CancellationToken>()))
                .Callback<NotificationDeliveryAttempt, CancellationToken>(
                    (attempt, _) => Attempts.Add(attempt))
                .Returns(Task.CompletedTask);

            var users = new Mock<IUserRepository>();
            users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, CancellationToken _) =>
                    Users.FirstOrDefault(u => u.Id == id));
            users.Setup(r => r.ClearDeviceTokenFromAllUsersAsync(
                    It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string token, CancellationToken _) =>
                {
                    var owners = Users.Where(u => u.DeviceToken == token).ToList();
                    foreach (var owner in owners) owner.ClearDeviceToken(token);
                    return owners.Count;
                });

            var fcm = new Mock<IFcmService>();
            fcm.Setup(f => f.SendNotificationAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<Dictionary<string, string>?>()))
                .Returns((string _, string title, string body,
                    Dictionary<string, string>? _) =>
                {
                    SentPushes.Add((title, body));
                    var next = FcmResults.Count > 0
                        ? FcmResults.Dequeue()
                        : () => FcmSendResult.Success("provider-1");
                    return Task.FromResult(next());
                });

            return new NotificationDispatchJob(
                notifications.Object, users.Object, fcm.Object,
                Mock.Of<IUnitOfWork>(),
                NullLogger<NotificationDispatchJob>.Instance);
        }
    }

    [Fact]
    public async Task Success_RecordsAttemptAndMarksSentWithLockScreenText()
    {
        var harness = new Harness();
        var notification = harness.Due();

        await harness.Build().Invoke();

        Assert.Equal(NotificationPushState.Sent, notification.PushState);
        Assert.Equal(1, notification.PushAttemptCount);
        Assert.Equal("provider-1", notification.PushProviderMessageId);
        var push = Assert.Single(harness.SentPushes);
        // صياغة القالب المركزي بلغة المستلم الحالية بتسبق النص
        // المحفوظ على الصف، فمفيش تفاصيل بتطلع لشاشة القفل.
        Assert.Equal("تحديث على تبرعك", push.Title);
        Assert.Equal("فيه تحديث على تبرعك، راجع التفاصيل داخل التطبيق.", push.Body);
        var attempt = Assert.Single(harness.Attempts);
        Assert.Equal(NotificationDeliveryOutcome.Succeeded, attempt.Outcome);
        Assert.Equal(1, attempt.AttemptNumber);
        Assert.Equal("provider-1", attempt.ProviderMessageId);
        Assert.Null(attempt.NextRetryAtUtc);
    }

    [Fact]
    public async Task RetryableFailure_ReschedulesWithBackoffThenSucceeds()
    {
        var harness = new Harness();
        var notification = harness.Due();
        harness.FcmResults.Enqueue(() => FcmSendResult.Failure(
            "Unavailable", "المزوّد مش متاح", isRetryable: true));
        var job = harness.Build();

        await job.Invoke();

        Assert.Equal(NotificationPushState.Scheduled, notification.PushState);
        Assert.Equal(1, notification.PushAttemptCount);
        Assert.Equal("Unavailable", notification.LastPushErrorCode);
        Assert.True(notification.PushScheduledForUtc > DateTime.UtcNow.AddSeconds(30));
        Assert.True(notification.PushScheduledForUtc < DateTime.UtcNow.AddMinutes(2));
        var failed = Assert.Single(harness.Attempts);
        Assert.Equal(NotificationDeliveryOutcome.Failed, failed.Outcome);
        Assert.Equal(notification.PushScheduledForUtc, failed.NextRetryAtUtc);

        // ميعاد الإعادة وصل والمزوّد رجع: نفس الصف بيتبعت ويتقفل.
        notification.ReschedulePush(DateTime.UtcNow.AddMinutes(-1), "test_due");
        await job.Invoke();

        Assert.Equal(NotificationPushState.Sent, notification.PushState);
        Assert.Equal(2, notification.PushAttemptCount);
        Assert.Equal(2, harness.Attempts.Count);
        Assert.Equal(NotificationDeliveryOutcome.Succeeded, harness.Attempts[1].Outcome);
    }

    [Fact]
    public async Task RetriesExhausted_FailsFinalAfterBoundedAttempts()
    {
        var harness = new Harness();
        var notification = harness.Due();
        for (var i = 0; i < NotificationDispatchJob.MaxPushAttempts; i++)
            harness.FcmResults.Enqueue(() => FcmSendResult.Failure(
                "Internal", "عطل مؤقت", isRetryable: true));
        var job = harness.Build();

        for (var i = 0; i < NotificationDispatchJob.MaxPushAttempts; i++)
        {
            await job.Invoke();
            if (notification.PushState == NotificationPushState.Scheduled)
                notification.ReschedulePush(DateTime.UtcNow.AddMinutes(-1), "test_due");
        }

        Assert.Equal(NotificationPushState.Failed, notification.PushState);
        Assert.Equal(NotificationDispatchJob.MaxPushAttempts, notification.PushAttemptCount);
        Assert.Equal(NotificationDispatchJob.MaxPushAttempts, harness.Attempts.Count);
        Assert.Null(harness.Attempts[^1].NextRetryAtUtc);
        Assert.Equal("Internal", notification.LastPushErrorCode);

        // بعد الفشل النهائي مفيش محاولات تانية.
        await job.Invoke();
        Assert.Equal(NotificationDispatchJob.MaxPushAttempts, harness.Attempts.Count);
    }

    [Fact]
    public async Task Unregistered_ClearsDeadTokenFromAllAccountsAndFailsFinal()
    {
        var harness = new Harness();
        var otherAccount = new User("حساب تاني على نفس الجهاز", "01000000011");
        otherAccount.UpdateDeviceToken("token-1");
        harness.Users.Add(otherAccount);
        var notification = harness.Due();
        harness.FcmResults.Enqueue(() => FcmSendResult.Failure(
            "unregistered", "التوكن مش مسجل", isTokenInvalid: true));

        await harness.Build().Invoke();

        Assert.Equal(NotificationPushState.Failed, notification.PushState);
        Assert.Null(harness.User.DeviceToken);
        Assert.Null(otherAccount.DeviceToken);
        var attempt = Assert.Single(harness.Attempts);
        Assert.Equal("unregistered", attempt.ErrorCode);
        Assert.Null(attempt.NextRetryAtUtc);
    }

    [Fact]
    public async Task Skipped_SuppressedAndRecordedWithoutCountingAsSent()
    {
        var harness = new Harness();
        var notification = harness.Due();
        harness.FcmResults.Enqueue(() => FcmSendResult.Skipped(
            "preference_off_or_no_owner", "الإشعارات اتقفلت"));

        await harness.Build().Invoke();

        Assert.Equal(NotificationPushState.Suppressed, notification.PushState);
        Assert.Null(notification.PushSentAtUtc);
        var attempt = Assert.Single(harness.Attempts);
        Assert.Equal(NotificationDeliveryOutcome.Skipped, attempt.Outcome);
    }

    [Fact]
    public async Task FcmThrows_TreatedAsRecordedRetryableAttempt()
    {
        var harness = new Harness();
        var notification = harness.Due();
        harness.FcmResults.Enqueue(
            () => throw new InvalidOperationException("boom"));

        await harness.Build().Invoke();

        Assert.Equal(NotificationPushState.Scheduled, notification.PushState);
        var attempt = Assert.Single(harness.Attempts);
        Assert.Equal(NotificationDeliveryOutcome.Failed, attempt.Outcome);
        Assert.Equal("send_exception", attempt.ErrorCode);
        Assert.NotNull(attempt.NextRetryAtUtc);
    }

    [Fact]
    public async Task GroupedSummary_OneAttemptCoversTheGroup()
    {
        var harness = new Harness();
        var first = harness.Due();
        var second = harness.Due();

        await harness.Build().Invoke();

        Assert.Single(harness.SentPushes);
        Assert.Single(harness.Attempts);
        var states = new[] { first.PushState, second.PushState };
        Assert.Contains(NotificationPushState.Sent, states);
        Assert.Contains(NotificationPushState.GroupedIntoSummary, states);
    }

    [Fact]
    public async Task BroadcastFailure_DoesNotFailSavedOperation_AndOutboxPrecedesCommit()
    {
        var donor = new User("متبرع", "01000000012");
        donor.UpdateDeviceToken("token-donor");
        var donation = new Donation(donor.Id, 500m, null);
        var order = new List<string>();

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByIdForUpdateAsync(donation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(donor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donor);
        var notifications = new Mock<INotificationRepository>();
        notifications.Setup(r => r.AddAsync(
                It.IsAny<Notification>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var smart = new Mock<ISmartNotificationService>();
        smart.Setup(s => s.NotifyAsync(
                It.IsAny<Notification>(), It.IsAny<string?>(),
                It.IsAny<NotificationEventContext>(), It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("outbox"))
            .ReturnsAsync((NotificationDecision)null!);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("commit"))
            .Returns(Task.CompletedTask);
        var events = new Mock<ICaseUpdateService>();
        events.Setup(e => e.NotifyNotificationCreatedAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("hub down"));
        events.Setup(e => e.NotifyDonationRejectedAsync(
                It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string?>(),
                It.IsAny<Guid?>(), It.IsAny<decimal>()))
            .ThrowsAsync(new InvalidOperationException("hub down"));

        var handler = new RejectDonationCommandHandler(
            donations.Object, Mock.Of<ICaseRepository>(), users.Object,
            notifications.Object, smart.Object, unitOfWork.Object, events.Object);

        var result = await handler.Handle(
            new RejectDonationCommand(donation.Id, "سبب"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "outbox", "commit" }, order);
    }
}
