using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.ReviewQueue;

/// <summary>
/// تنفيذ تغطية طوابير المراجعة. بيتنادى بعد حفظ العملية الأصلية (أو من
/// الجوب الدوري)، وبيعيد حساب الطابور من البيانات نفسها بدل ما يثق في
/// حدث واحد: كده العدد اللي في الإشعار هو الطابور الحقيقي دايمًا،
/// والقرارات اللي بتنقّص الطابور بتتصلح في نفس التحديث أو في الجوب.
///
/// المحفوظ: صف واحد غير مقروء لكل مستخدم وطابور، عنوانه ثابت ونصه عددي
/// بيتحدّث مكانه، فالبادج بيتحرك فورًا من غير ما القائمة تتملى صف لكل
/// تبرع. لو قراه، الحدث الجاي بيفتح صف جديد. ولو الطابور فضي، الصف
/// بيتعلّم مقروء عشان البادج ما يكدبش.
///
/// نفس الشخص ما يوصلهوش نفس الشغل مرتين بصفتين: اللي حكيم وباحث في نفس
/// الوقت بيوصله إشعار مجمّع واحد بس بالأولوية الأعلى (الحكيم)، وأعداد
/// طلبات البحث بتندمج في نفس الصف والـpush بدل صف وpush تانيين بصفة
/// الباحث. وسقف العشرة للـpush الخارجي بس؛ المحفوظ والبادج وإشارة
/// SignalR الصامتة برّه الحساب خالص.
/// </summary>
public class ReviewQueueNotifier(
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    IDonationRepository donationRepository,
    IInKindDonationRepository inKindDonationRepository,
    ICaseRepository caseRepository,
    ISmartNotificationService smartNotifications,
    ICaseUpdateService caseUpdateService,
    IUnitOfWork unitOfWork,
    ReviewQueuePushState pushState,
    TimeProvider timeProvider,
    ILogger<ReviewQueueNotifier> logger) : IReviewQueueNotifier
{
    public const string HakimQueueTitle = "طابور مراجعة الحكيم";
    public const string ResearcherQueueTitle = "طلبات بحث مستنية";

    private const string HakimQueueKey = "hakim";
    private const string ResearcherQueueKey = "researcher";

    public async Task RefreshHakimQueueAsync(CancellationToken ct = default)
    {
        try
        {
            var snapshot = await BuildHakimSnapshotAsync(ct);
            var hakims = await userRepository.GetByRoleAsync(CaseAccess.HakimRole, ct);
            var researchers = await userRepository.GetByRoleAsync(CaseAccess.ResearcherRole, ct);
            var researcherIds = researchers.Select(u => u.Id).ToHashSet();

            // حكيم بس: طابور الحكيم. حكيم وباحث: إشعار واحد مدمج بالأولوية
            // الأعلى، فيه أعداد الطابورين، بدل إشعارين لنفس الشخص.
            var hakimOnly = hakims.Where(u => !researcherIds.Contains(u.Id)).ToList();
            var dualRole = hakims.Where(u => researcherIds.Contains(u.Id)).ToList();

            await ApplyAsync(hakimOnly, HakimQueueKey, HakimQueueTitle,
                PushNotificationData.ReviewQueueHakim, snapshot, ct);

            if (dualRole.Count > 0)
            {
                var combined = Combine(snapshot, await BuildResearcherSnapshotAsync(ct));
                await ApplyAsync(dualRole, HakimQueueKey, HakimQueueTitle,
                    PushNotificationData.ReviewQueueHakim, combined, ct);
                // أي صف باحث قديم عندهم بيتمسح من البادج: المدمج هو الوحيد
                await ApplyAsync(dualRole, ResearcherQueueKey, ResearcherQueueTitle,
                    PushNotificationData.ReviewQueueResearcher,
                    ReviewQueueSnapshot.Empty, ct);
            }
        }
        catch (Exception ex)
        {
            // الإشعار ما يوقعش العملية اللي خلصت: المحفوظ هيتصلح في الجوب.
            logger.LogWarning(ex, "تعذر تحديث إشعار طابور مراجعة الحكيم");
        }
    }

    public async Task RefreshResearcherQueueAsync(CancellationToken ct = default)
    {
        try
        {
            var snapshot = await BuildResearcherSnapshotAsync(ct);
            var researchers = await userRepository.GetByRoleAsync(CaseAccess.ResearcherRole, ct);
            var hakims = await userRepository.GetByRoleAsync(CaseAccess.HakimRole, ct);
            var hakimIds = hakims.Select(u => u.Id).ToHashSet();

            var researcherOnly = researchers.Where(u => !hakimIds.Contains(u.Id)).ToList();
            var dualRole = researchers.Where(u => hakimIds.Contains(u.Id)).ToList();

            await ApplyAsync(researcherOnly, ResearcherQueueKey, ResearcherQueueTitle,
                PushNotificationData.ReviewQueueResearcher, snapshot, ct);

            if (dualRole.Count > 0)
            {
                // نفس الدمج من الناحية التانية: طلب بحث جديد ما يعملش
                // إشعار باحث منفصل للي هو حكيم أصلًا، بيحدّث المدمج بس.
                var combined = Combine(await BuildHakimSnapshotAsync(ct), snapshot);
                await ApplyAsync(dualRole, HakimQueueKey, HakimQueueTitle,
                    PushNotificationData.ReviewQueueHakim, combined, ct);
                await ApplyAsync(dualRole, ResearcherQueueKey, ResearcherQueueTitle,
                    PushNotificationData.ReviewQueueResearcher,
                    ReviewQueueSnapshot.Empty, ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر تحديث إشعار طابور طلبات البحث");
        }
    }

    // دمج طابورين لشخص واحد بصفتين في لقطة واحدة: الأعداد بتتجمع في
    // نص عددي واحد وأقدم عنصر هو الأقدم في الاتنين.
    private static ReviewQueueSnapshot Combine(
        ReviewQueueSnapshot hakim, ReviewQueueSnapshot researcher) =>
        new(hakim.Categories.Concat(researcher.Categories).ToList(),
            Oldest(new[] { hakim.OldestPendingAtUtc, researcher.OldestPendingAtUtc }));

    public async Task RefreshAllQueuesAsync(CancellationToken ct = default)
    {
        await RefreshHakimQueueAsync(ct);
        await RefreshResearcherQueueAsync(ct);
    }

    private async Task<ReviewQueueSnapshot> BuildHakimSnapshotAsync(CancellationToken ct)
    {
        var donations = await donationRepository.GetByStatusAsync(DonationStatus.Pending, ct);

        // تعهد عيني مستني قبول، وإثبات تسليم مستني تأكيد: الاتنين قرار حكيم.
        var pledges = (await inKindDonationRepository.GetAllAsync(
            d => d.Status == DonationStatus.Pending
                || (d.Status == DonationStatus.Verified && d.ProofSubmittedAt != null), ct)).ToList();
        var pendingPledges = pledges.Where(d => d.Status == DonationStatus.Pending).ToList();
        var pendingProofs = pledges.Where(d => d.Status == DonationStatus.Verified).ToList();

        // حالة جديدة لسه ما اتطلبش بحثها، وحالة تقريرها الميداني وصل
        // ومستنية قرار النشر. المعلّقة على هوية صاحبها برّه: دي في فئة
        // الهوية، وحسابها مرتين بيضخّم الطابور.
        var newCases = (await caseRepository.GetCasesByStatusAsync(CaseStatus.Pending, ct))
            .Where(c => !c.IsAwaitingIdentity).ToList();
        var researchedCases = (await caseRepository.GetCasesByStatusAsync(CaseStatus.Researched, ct))
            .Where(c => !c.IsAwaitingIdentity).ToList();

        var identities = await userRepository.GetByStatusAsync(UserIdentityStatus.Pending, ct);

        var oldest = Oldest(
            donations.Select(d => (DateTime?)d.CreatedAt)
                .Concat(pendingPledges.Select(d => (DateTime?)d.CreatedAt))
                .Concat(pendingProofs.Select(d => d.ProofSubmittedAt))
                .Concat(newCases.Select(c => (DateTime?)c.CreatedAt))
                .Concat(researchedCases.Select(c => (DateTime?)c.CreatedAt))
                .Concat(identities.Select(u => u.IdentitySubmittedAt)));

        return new ReviewQueueSnapshot(new[]
        {
            ("تبرعات مالية بانتظار المراجعة", donations.Count),
            ("تعهدات عينية بانتظار المراجعة", pendingPledges.Count),
            ("إثباتات تسليم بانتظار التأكيد", pendingProofs.Count),
            ("حالات جديدة بانتظار المراجعة", newCases.Count),
            ("تقارير ميدانية بانتظار القرار", researchedCases.Count),
            ("هويات بانتظار المراجعة", identities.Count),
        }, oldest);
    }

    private async Task<ReviewQueueSnapshot> BuildResearcherSnapshotAsync(CancellationToken ct)
    {
        var researchRequests = (await caseRepository.GetCasesByStatusAsync(CaseStatus.NeedsResearch, ct))
            .Where(c => !c.IsAwaitingIdentity).ToList();

        return new ReviewQueueSnapshot(new[]
        {
            ("طلبات بحث بانتظار الباحث", researchRequests.Count),
        }, Oldest(researchRequests.Select(c => (DateTime?)c.CreatedAt)));
    }

    private static DateTime? Oldest(IEnumerable<DateTime?> times)
    {
        var values = times.Where(t => t.HasValue).Select(t => t!.Value).ToList();
        return values.Count == 0 ? null : values.Min();
    }

    private async Task ApplyAsync(
        IReadOnlyList<User> recipients,
        string queueKey,
        string title,
        string pushType,
        ReviewQueueSnapshot snapshot,
        CancellationToken ct)
    {
        foreach (var recipient in recipients.Where(u => u.IsActive))
        {
            try
            {
                await ApplyToRecipientAsync(recipient, queueKey, title, pushType, snapshot, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "تعذر تحديث إشعار الطابور {Queue} للمستخدم {UserId}", queueKey, recipient.Id);
            }
        }
    }

    private async Task ApplyToRecipientAsync(
        User recipient,
        string queueKey,
        string title,
        string pushType,
        ReviewQueueSnapshot snapshot,
        CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var message = snapshot.ToNumericMessage();
        var existing = await notificationRepository.GetLatestUnreadByTitleAsync(
            recipient.Id, title, ct);

        Notification? notification = existing;
        var changed = false;

        if (snapshot.Total == 0)
        {
            if (existing is null) return;
            existing.UpdateMessage(message);
            existing.MarkAsRead();
            changed = true;
        }
        else if (existing is null)
        {
            notification = new Notification(recipient.Id, title, message);
            await notificationRepository.AddAsync(notification, ct);
            changed = true;
        }
        else if (existing.Message != message)
        {
            existing.UpdateMessage(message);
            changed = true;
        }

        if (changed)
        {
            await unitOfWork.SaveChangesAsync(ct);

            // إشارة إعادة تحميل القائمة والبادج عند الموبايل، بعد الحفظ بس.
            await caseUpdateService.NotifyNotificationCreatedAsync(
                recipient.Id, notification!.Id, notification.Title, notification.Message);
        }

        if (snapshot.Total == 0 || notification is null) return;

        var (lastPushAt, lastTotal, pushesToday) = pushState.Read(recipient.Id, queueKey, nowUtc);
        // تفضيلات الحساب قبل الإرسال: كتم تصنيف الطوابير وهدوء
        // المستخدم بيوقفوا الـpush بس، والمحفوظ والبادج وصلوا فوق.
        if (!ReviewQueuePushPolicy.ShouldPush(
                snapshot, nowUtc, lastPushAt, lastTotal, pushesToday,
                recipient.NotificationQuietStartHour,
                recipient.NotificationQuietEndHour,
                recipient.IsNotificationCategoryEnabled(NotificationCategory.ReviewQueue)))
            return;

        // المستحق عند سياسة الطابور بيعدي على محرك القرار قبل أي
        // push: تشغيلي للدور بعدّاد الطابور الحقيقي، بيحترم سقف
        // العشرة على مستوى المستخدم كله والمنافسة والملخص،
        // والمحرك يجمّعه أو يأجّله أو يبعته. النص عددي بس: لا
        // أسماء ولا مبالغ ولا أسباب على شاشة القفل، والمحفوظ
        // والبادج وSignalR صامتين وبرّه سقف العشرة.
        var decision = await smartNotifications.NotifyAsync(
            notification, recipient.DeviceToken,
            new NotificationEventContext(
                pushType,
                queueKey == HakimQueueKey
                    ? NotificationRecipientRelation.Hakim
                    : NotificationRecipientRelation.Researcher,
                NotificationPriority.Operational,
                EventKey: $"{pushType}:{queueKey}",
                NotificationsEnabled: recipient.NotificationsEnabled,
                OperationalQueueCount: snapshot.Total), ct);

        // اتبعت أو اتجدول: نسجّل عشان الـcooldown ما يعيدش القرار
        // كل تحديث ويأجّل المستحق على طول. المحفوظ بس (سقف أو
        // منافسة أو كتم) ما بيتسجلش، فيتراجع في الجوب الجاي.
        if (decision.Outcome is NotificationDecisionOutcome.PushNow
            or NotificationDecisionOutcome.Grouped
            or NotificationDecisionOutcome.Deferred)
            pushState.RecordPush(recipient.Id, queueKey, snapshot.Total, nowUtc);
    }
}
