using System.Linq.Expressions;
using Microsoft.Extensions.Logging;
using Moq;
using Tawasol.Application.Features.Cases.Commands.ApproveCase;
using Tawasol.Application.Features.Donations.Commands.RejectDonation;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Users.Commands.ReviewIdentity;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// تغطية الأحداث اللي كانت SignalR بس: رفض تبرع مالي للمتبرع، نشر حالة
// لصاحبها، قبول/رفض هوية لصاحبها، وطوابير الحكيم والباحث مجمّعة عددية.
// سبب الرفض جوه التطبيق في الإشعار المحفوظ، ومش على شاشة القفل أبدًا.
public class MissingNotificationCoverageTests
{
    private sealed class FakeTimeProvider(DateTime utcNow) : TimeProvider
    {
        public DateTime UtcNow { get; set; } = utcNow;
        public override DateTimeOffset GetUtcNow() => new(UtcNow, TimeSpan.Zero);
    }

    private static (Mock<INotificationRepository> Repo, List<Notification> Saved) CapturingNotifications()
    {
        var saved = new List<Notification>();
        var repo = new Mock<INotificationRepository>();
        repo.Setup(r => r.AddAsync(It.IsAny<Notification>(), It.IsAny<CancellationToken>()))
            .Callback<Notification, CancellationToken>((n, _) => saved.Add(n))
            .Returns(Task.CompletedTask);
        return (repo, saved);
    }

    private static (Mock<ISmartNotificationService> Smart, List<NotificationEventContext> Contexts)
        CapturingSmart()
    {
        var contexts = new List<NotificationEventContext>();
        var smart = new Mock<ISmartNotificationService>();
        smart.Setup(s => s.NotifyAsync(
                It.IsAny<Notification>(), It.IsAny<string?>(),
                It.IsAny<NotificationEventContext>(), It.IsAny<CancellationToken>()))
            .Callback<Notification, string?, NotificationEventContext, CancellationToken>(
                (_, _, context, _) => contexts.Add(context))
            .ReturnsAsync(new Tawasol.Application.Features.Notifications.Decision.NotificationDecision(
                Tawasol.Application.Features.Notifications.Decision.NotificationDecisionOutcome.Grouped,
                "test", null, "test"));
        return (smart, contexts);
    }

    [Fact]
    public async Task Rejected_financial_donation_notifies_donor_with_reason_inside_app_only()
    {
        var donor = new User("متبرع", "01000000001");
        donor.UpdateDeviceToken("token-1");
        var donation = new Donation(donor.Id, 500m, null);

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByIdForUpdateAsync(donation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(donor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donor);
        var (notifications, saved) = CapturingNotifications();
        var (smart, contexts) = CapturingSmart();

        var handler = new RejectDonationCommandHandler(
            donations.Object, Mock.Of<ICaseRepository>(), users.Object,
            notifications.Object, smart.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(
            new RejectDonationCommand(donation.Id, "إيصال التحويل مش واضح"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var notification = Assert.Single(saved);
        Assert.Equal(donor.Id, notification.UserId);
        Assert.Contains("إيصال التحويل مش واضح", notification.Message);

        var context = Assert.Single(contexts);
        Assert.Equal("donation_rejected", context.Type);
        Assert.Equal(NotificationRecipientRelation.Donor, context.Relation);
        Assert.Equal(NotificationPriority.Personal, context.Priority);
        Assert.DoesNotContain("إيصال التحويل مش واضح", context.PushTitle + context.PushBody);
        Assert.DoesNotContain("500", context.PushTitle + context.PushBody);
        Assert.Equal("notifications",
            PushNotificationData.For(notification, context.Type)["target"]);
    }

    [Fact]
    public async Task Rejected_guest_donation_has_no_account_to_notify()
    {
        var donation = Donation.CreateGuest(100m, null, "ABC234");
        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByIdForUpdateAsync(donation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation);
        var (notifications, saved) = CapturingNotifications();
        var (smart, contexts) = CapturingSmart();

        var handler = new RejectDonationCommandHandler(
            donations.Object, Mock.Of<ICaseRepository>(), Mock.Of<IUserRepository>(),
            notifications.Object, smart.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(
            new RejectDonationCommand(donation.Id, "سبب"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(saved);
        Assert.Empty(contexts);
    }

    [Fact]
    public async Task Published_case_notifies_owner_and_researcher_once_each()
    {
        var owner = new User("صاحب الحالة", "01000000002");
        owner.UpdateDeviceToken("token-owner");
        var researcher = new User("باحث", "01000000003");
        researcher.UpdateDeviceToken("token-researcher");

        var @case = new Case("حالة", "وصف", null, 1000m, CaseItemType.Monetary, owner.Id);
        @case.SubmitResearch(new VerificationReport(@case.Id, researcher.Id, "ملاحظات", false));

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(@case);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(owner.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(owner);
        users.Setup(r => r.GetByIdAsync(researcher.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(researcher);
        var (notifications, saved) = CapturingNotifications();
        var (smart, contexts) = CapturingSmart();

        var handler = new ApproveCaseCommandHandler(
            cases.Object, users.Object, notifications.Object, smart.Object,
            Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(
            new ApproveCaseCommand(@case.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, saved.Count);
        Assert.Contains(saved, n => n.UserId == owner.Id && n.Message.Contains("اتنشرت"));
        Assert.Contains(saved, n => n.UserId == researcher.Id);
        Assert.Equal(2, contexts.Count);
        Assert.All(contexts, c => Assert.Equal("case_published", c.Type));
        Assert.Contains(contexts, c => c.Relation == NotificationRecipientRelation.CaseOwner
            && c.Priority == NotificationPriority.Personal);
        Assert.Contains(contexts, c => c.Relation == NotificationRecipientRelation.Researcher
            && c.Priority == NotificationPriority.Operational);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Identity_decision_notifies_owner_with_reason_inside_app_only(bool approve)
    {
        var user = new User("مستخدم", "01000000004");
        user.UpdateDeviceToken("token-user");
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetAwaitingIdentityByCreatorAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Case>());
        var (notifications, saved) = CapturingNotifications();
        var (smart, contexts) = CapturingSmart();

        var handler = new ReviewIdentityCommandHandler(
            users.Object, cases.Object, Mock.Of<IPendingFileDeletionRepository>(),
            Mock.Of<IFileCleanupService>(), notifications.Object, smart.Object,
            Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>(),
            Mock.Of<ILogger<ReviewIdentityCommandHandler>>());

        var result = await handler.Handle(
            new ReviewIdentityCommand(user.Id, approve, approve ? null : "الصورة مش واضحة", Guid.NewGuid()),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var notification = Assert.Single(saved);
        Assert.Equal(user.Id, notification.UserId);
        var context = Assert.Single(contexts);
        Assert.Equal(approve ? "identity_approved" : "identity_rejected", context.Type);
        Assert.Equal(NotificationRecipientRelation.AccountOwner, context.Relation);
        Assert.Equal(NotificationPriority.Personal, context.Priority);
        if (!approve)
        {
            Assert.Contains("الصورة مش واضحة", notification.Message);
            Assert.DoesNotContain("الصورة مش واضحة", context.PushTitle + context.PushBody);
        }
    }

    private sealed class QueueHarness
    {
        public User Hakim { get; } = new("الحكيم", "01000000005");
        public List<Donation> PendingDonations { get; set; } = new();
        public List<Case> ResearchRequests { get; set; } = new();
        public bool DualRole { get; set; }
        private readonly Dictionary<string, Notification> _existingByTitle = new();
        public List<Notification> Saved { get; } = new();
        public List<NotificationEventContext> Pushes { get; } = new();
        public FakeTimeProvider Time { get; } =
            new(new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc)); // 12:00 القاهرة

        public ReviewQueueNotifier Build()
        {
            Hakim.UpdateDeviceToken("token-hakim");

            var users = new Mock<IUserRepository>();
            users.Setup(r => r.GetByRoleAsync("Hakim", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<User> { Hakim });
            // بصفتين: نفس الشخص حكيم وباحث، مش مستخدمين مختلفين
            var researcher = DualRole ? Hakim : new User("باحث", "01000000006");
            researcher.UpdateDeviceToken("token-researcher");
            users.Setup(r => r.GetByRoleAsync("Researcher", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<User> { researcher });
            users.Setup(r => r.GetByStatusAsync(UserIdentityStatus.Pending, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<User>());

            var donations = new Mock<IDonationRepository>();
            donations.Setup(r => r.GetByStatusAsync(DonationStatus.Pending, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => PendingDonations);

            var pledges = new Mock<IInKindDonationRepository>();
            pledges.Setup(r => r.GetAllAsync(
                    It.IsAny<Expression<Func<InKindDonation, bool>>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<InKindDonation>());

            var cases = new Mock<ICaseRepository>();
            cases.Setup(r => r.GetCasesByStatusAsync(It.IsAny<CaseStatus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((CaseStatus status, CancellationToken _) =>
                    status == CaseStatus.NeedsResearch
                        ? ResearchRequests
                        : new List<Case>());

            var notifications = new Mock<INotificationRepository>();
            notifications.Setup(r => r.GetLatestUnreadByTitleAsync(
                    It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, string title, CancellationToken _) =>
                    _existingByTitle.TryGetValue(title, out var existing) ? existing : null);
            notifications.Setup(r => r.AddAsync(It.IsAny<Notification>(), It.IsAny<CancellationToken>()))
                .Callback<Notification, CancellationToken>((n, _) =>
                {
                    Saved.Add(n);
                    _existingByTitle[n.Title] = n;
                })
                .Returns(Task.CompletedTask);

            var smart = new Mock<ISmartNotificationService>();
            smart.Setup(s => s.NotifyAsync(
                    It.IsAny<Notification>(), It.IsAny<string?>(),
                    It.IsAny<NotificationEventContext>(), It.IsAny<CancellationToken>()))
                .Callback<Notification, string?, NotificationEventContext, CancellationToken>(
                    (notification, _, context, _) =>
                    {
                        Pushes.Add(context);
                        notification.ApplyDecision(
                            context.Type, context.Priority, context.Relation,
                            "review_queue", context.EventKey ?? "review_queue",
                            null, NotificationPushState.Scheduled, DateTime.UtcNow,
                            "test", context.PushTitle, context.PushBody);
                    })
                .ReturnsAsync(new Tawasol.Application.Features.Notifications.Decision.NotificationDecision(
                    Tawasol.Application.Features.Notifications.Decision.NotificationDecisionOutcome.Grouped,
                    "test", null, "test"));

            return new ReviewQueueNotifier(
                users.Object, notifications.Object, donations.Object, pledges.Object,
                cases.Object, smart.Object, Mock.Of<ICaseUpdateService>(),
                Mock.Of<IUnitOfWork>(), new ReviewQueuePushState(), Time,
                Mock.Of<ILogger<ReviewQueueNotifier>>());
        }
    }

    private static List<Donation> Donations(int count) =>
        Enumerable.Range(0, count)
            .Select(_ => new Donation(Guid.NewGuid(), 100m, null))
            .ToList();

    [Fact]
    public async Task Hakim_queue_saved_immediately_and_push_aggregated_at_threshold()
    {
        var harness = new QueueHarness { PendingDonations = Donations(2) };
        var notifier = harness.Build();

        // حدثين بس: محفوظ وبادج فورًا، وpush لسه ما اتجدولش
        await notifier.RefreshHakimQueueAsync();
        var saved = Assert.Single(harness.Saved);
        Assert.Contains("2 تبرعات مالية بانتظار المراجعة", saved.Message);
        Assert.NotEqual(NotificationPushState.Scheduled, saved.PushState);

        // الطابور وصل الحد: نفس الصف بيتحدّث عدديًا وpush مجمّع
        // واحد بيتحط في الـoutbox للعامل الخلفي
        harness.PendingDonations = Donations(5);
        await notifier.RefreshHakimQueueAsync();
        Assert.Single(harness.Saved);
        Assert.Contains("5 تبرعات مالية بانتظار المراجعة", saved.Message);
        var push = Assert.Single(harness.Pushes);
        Assert.Equal("review_queue_hakim", push.Type);
        Assert.Equal(NotificationRecipientRelation.Hakim, push.Relation);
        Assert.Equal(NotificationPriority.Operational, push.Priority);
        Assert.Equal(5, push.OperationalQueueCount);
        Assert.Equal(NotificationPushState.Scheduled, saved.PushState);
        Assert.Contains("5 تبرعات", saved.PushBody);

        // حدث كمان جوه الـcooldown: العدد بيتحدّث في المحفوظ
        // وفي نص الـpush المستني، من غير جدولة تانية
        harness.PendingDonations = Donations(6);
        await notifier.RefreshHakimQueueAsync();
        Assert.Contains("6 تبرعات مالية بانتظار المراجعة", saved.Message);
        Assert.Contains("6 تبرعات", saved.PushBody);
    }

    [Fact]
    public async Task Hakim_queue_push_waits_out_quiet_hours_but_saved_does_not()
    {
        var harness = new QueueHarness { PendingDonations = Donations(9) };
        harness.Time.UtcNow = new DateTime(2026, 12, 15, 23, 0, 0, DateTimeKind.Utc); // 01:00 القاهرة
        var notifier = harness.Build();

        await notifier.RefreshHakimQueueAsync();
        var saved = Assert.Single(harness.Saved);
        Assert.NotEqual(NotificationPushState.Scheduled, saved.PushState);

        // الصبح بعد الهدوء الجوب بيجدول المستحق من غير حدث جديد
        harness.Time.UtcNow = new DateTime(2026, 12, 16, 6, 30, 0, DateTimeKind.Utc); // 08:30 القاهرة
        await notifier.RefreshHakimQueueAsync();
        Assert.Equal(NotificationPushState.Scheduled, saved.PushState);
    }

    [Fact]
    public async Task Hakim_and_researcher_in_one_person_gets_one_merged_notification()
    {
        // نفس الشخص بصفتين: إشعار مجمّع واحد بالأولوية الأعلى (الحكيم)
        // فيه أعداد الطابورين، مش صف وpush للحكيم وصف وpush للباحث.
        var harness = new QueueHarness
        {
            DualRole = true,
            PendingDonations = Donations(5),
            ResearchRequests = new List<Case>
            {
                new("حالة 1", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid()),
                new("حالة 2", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid()),
                new("حالة 3", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid()),
            },
        };
        var notifier = harness.Build();

        await notifier.RefreshAllQueuesAsync();

        var saved = Assert.Single(harness.Saved);
        Assert.Equal(ReviewQueueNotifier.HakimQueueTitle, saved.Title);
        Assert.Contains("5 تبرعات مالية بانتظار المراجعة", saved.Message);
        Assert.Contains("3 طلبات بحث بانتظار الباحث", saved.Message);
        var push = Assert.Single(harness.Pushes);
        Assert.Equal("review_queue_hakim", push.Type);
        Assert.Equal(8, push.OperationalQueueCount);
        Assert.Equal(NotificationPushState.Scheduled, saved.PushState);
        Assert.Contains("5 تبرعات", saved.PushBody);
        Assert.Contains("3 طلبات بحث", saved.PushBody);
    }

    [Fact]
    public async Task Silent_updates_do_not_consume_the_external_push_cap()
    {
        // سقف العشرة للـpush الخارجي بس: تحديثات محفوظ وبادج وSignalR
        // الصامتة، حتى لو عدّت عشرة، ما بتستهلكش منه حاجة.
        var harness = new QueueHarness { PendingDonations = Donations(2) };
        var notifier = harness.Build();

        for (var i = 0; i < 12; i++)
        {
            harness.PendingDonations = Donations(2 + i % 3); // 2 ثم 3 ثم 4...
            await notifier.RefreshHakimQueueAsync();
        }
        var saved = Assert.Single(harness.Saved);
        Assert.NotEqual(NotificationPushState.Scheduled, saved.PushState);

        harness.PendingDonations = Donations(5);
        await notifier.RefreshHakimQueueAsync();
        Assert.Equal(NotificationPushState.Scheduled, saved.PushState);
    }

    [Fact]
    public async Task Owner_who_also_researched_the_case_gets_one_notification()
    {
        // نفس الحدث ما يوصلش مرتين بصفتين: صاحب الحالة وباحثها واحد،
        // فيوصله إشعار واحد بصفة صاحب الحالة (الأولوية الأعلى).
        var owner = new User("صاحب وباحث", "01000000007");
        owner.UpdateDeviceToken("token-owner");

        var @case = new Case("حالة", "وصف", null, 1000m, CaseItemType.Monetary, owner.Id);
        @case.SubmitResearch(new VerificationReport(@case.Id, owner.Id, "ملاحظات", false));

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(@case);
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(owner.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(owner);
        var (notifications, saved) = CapturingNotifications();
        var (smart, contexts) = CapturingSmart();

        var handler = new ApproveCaseCommandHandler(
            cases.Object, users.Object, notifications.Object, smart.Object,
            Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(
            new ApproveCaseCommand(@case.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var notification = Assert.Single(saved);
        Assert.Contains("حالتك", notification.Message);
        var context = Assert.Single(contexts);
        Assert.Equal(NotificationRecipientRelation.AccountOwner, context.Relation);
    }

    [Fact]
    public async Task Researcher_queue_saved_numeric_without_individual_push()
    {
        var harness = new QueueHarness
        {
            ResearchRequests = new List<Case>
            {
                new("حالة", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid()),
            },
        };
        var notifier = harness.Build();

        await notifier.RefreshResearcherQueueAsync();

        var saved = Assert.Single(harness.Saved);
        Assert.Equal(ReviewQueueNotifier.ResearcherQueueTitle, saved.Title);
        Assert.Contains("1 طلبات بحث بانتظار الباحث", saved.Message);
        Assert.NotEqual(NotificationPushState.Scheduled, saved.PushState);
    }
}
