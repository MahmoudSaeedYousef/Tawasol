using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// تذكيرات طلبات الدفع المالية (قرارات محمود 3 و4 و9، 2026-12-19):
// مفيش انتهاء أو رفض تلقائي لأي تبرع أبدًا (حالة/صندوق عام/ضيف).
// قبل الإيصال التذكير للمتبرع، وبعد الإيصال للحكيم بس، والمعلّقة
// لنقص مرفقات ليها تذكير إكمال وبعد مهلتها بترجع للحكيم يحسمها
// (رفض/تمديد) والمبلغ يفضل محجوز. اسم الكلاس باقي عشان تسجيل
// الجدولة ما يتغيرش.
public class DonationConfirmationExpiryJob(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    ICaseUpdateService caseUpdateService,
    IUnitOfWork unitOfWork,
    ILogger<DonationConfirmationExpiryJob> logger,
    IReviewQueueNotifier? reviewQueueNotifier = null) : IInvocable
{
    public async Task Invoke()
    {
        logger.LogInformation(">>> Running DonationReminderJob (no auto-expiry)...");

        var pending = await donationRepository.GetByStatusAsync(DonationStatus.Pending);
        var now = DateTime.UtcNow;

        foreach (var donation in pending)
        {
            try
            {
                switch (donation.NextReminderAction(now))
                {
                    case DonationReminderAction.FirstReminder:
                        await SendDonorReminderAsync(donation, isFinal: false);
                        break;

                    case DonationReminderAction.FinalReminder:
                        await SendDonorReminderAsync(donation, isFinal: true);
                        break;

                    case DonationReminderAction.HakimReminder:
                        await SendHakimReminderAsync(donation);
                        break;

                    case DonationReminderAction.CompletionReminder:
                        await SendCompletionReminderAsync(donation);
                        break;

                    case DonationReminderAction.ReturnToHakim:
                        await ReturnSuspendedToHakimAsync(donation);
                        break;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "فشل معالجة تذكير طلب الدفع {DonationId}", donation.Id);
            }
        }
    }

    // تذكير متبرع لسه ما رفعش إيصال (طلب قديم)
    private async Task SendDonorReminderAsync(Donation donation, bool isFinal)
    {
        var ct = CancellationToken.None;
        var donor = donation.DonorId.HasValue
            ? await userRepository.GetByIdAsync(donation.DonorId.Value, ct)
            : null;
        if (donor == null)
        {
            donation.MarkReminderSent(isFinal);
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        var caseTitle = await CaseTitleAsync(donation, ct);
        var text = NotificationTemplates.DonationReminder(
            donor.PreferredLanguage, isFinal, donation.Amount, caseTitle,
            donation.HoursLeftToConfirm(DateTime.UtcNow));

        var notification = new Notification(donor.Id, text.Title, text.Message, donation.CaseId);
        await notificationRepository.AddAsync(notification, ct);
        donation.MarkReminderSent(isFinal);
        await unitOfWork.SaveChangesAsync(ct);

        await BroadcastAsync(notification, PushNotificationData.DonationReminder,
            $"{PushNotificationData.DonationReminder}:{donation.Id}:{(isFinal ? "final" : "first")}",
            $"confirm:{donation.Id}");
        await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
            new NotificationEventContext(
                PushNotificationData.DonationReminder,
                NotificationRecipientRelation.Donor,
                NotificationPriority.Personal,
                EventKey: $"{PushNotificationData.DonationReminder}:{donation.Id}:{(isFinal ? "final" : "first")}",
                SurfaceKey: $"confirm:{donation.Id}",
                NotificationsEnabled: donor.NotificationsEnabled,
                Language: donor.PreferredLanguage), ct);
    }

    // بعد رفع الإيصال القرار عند الحكيم: التذكير ليه هو بس،
    // ولا تذكير للمتبرع عن فعل مش بإيده
    private async Task SendHakimReminderAsync(Donation donation)
    {
        var ct = CancellationToken.None;
        var caseTitle = await CaseTitleAsync(donation, ct);
        var hakims = await userRepository.GetByRoleAsync("Hakim", ct) ?? [];

        foreach (var hakim in hakims.Where(h => h.IsActive))
        {
            var text = NotificationTemplates.DonationHakimReminder(
                hakim.PreferredLanguage, donation.Amount, caseTitle);
            var notification = new Notification(hakim.Id, text.Title, text.Message, donation.CaseId);
            await notificationRepository.AddAsync(notification, ct);

            await smartNotifications.NotifyAsync(notification, hakim.DeviceToken,
                new NotificationEventContext(
                    PushNotificationData.ReviewQueueHakim,
                    NotificationRecipientRelation.Hakim,
                    NotificationPriority.Personal,
                    EventKey: $"donation_hakim_reminder:{donation.Id}",
                    SurfaceKey: $"confirm:{donation.Id}",
                    NotificationsEnabled: hakim.NotificationsEnabled,
                    Language: hakim.PreferredLanguage), ct);

            await BroadcastAsync(notification, PushNotificationData.ReviewQueueHakim,
                $"donation_hakim_reminder:{donation.Id}", $"confirm:{donation.Id}");
        }

        donation.MarkHakimReminderSent(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);

        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        logger.LogInformation(
            "اتبعت تذكير للحكيم عن طلب دفع مستني قراره {DonationId}", donation.Id);
    }

    // تذكير إكمال المرفق الناقص في عملية معلّقة
    private async Task SendCompletionReminderAsync(Donation donation)
    {
        var ct = CancellationToken.None;
        var donor = donation.DonorId.HasValue
            ? await userRepository.GetByIdAsync(donation.DonorId.Value, ct)
            : null;

        donation.MarkCompletionReminderSent(DateTime.UtcNow);

        if (donor == null)
        {
            // ضيف: بيشوف الناقص والمهلة في متابعة التبرع بالكود
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        var hoursLeft = donation.CompletionDeadlineUtc.HasValue
            ? Math.Max(1, (int)Math.Ceiling(
                (donation.CompletionDeadlineUtc.Value - DateTime.UtcNow).TotalHours))
            : 0;
        var text = NotificationTemplates.DonationCompletionReminder(
            donor.PreferredLanguage, donation.SuspensionReason, hoursLeft);
        var notification = new Notification(donor.Id, text.Title, text.Message, donation.CaseId);
        await notificationRepository.AddAsync(notification, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await BroadcastAsync(notification, PushNotificationData.DonationCompletionReminder,
            $"donation_completion_reminder:{donation.Id}", $"confirm:{donation.Id}");
        await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
            new NotificationEventContext(
                PushNotificationData.DonationCompletionReminder,
                NotificationRecipientRelation.Donor,
                NotificationPriority.Personal,
                EventKey: $"donation_completion_reminder:{donation.Id}",
                SurfaceKey: $"confirm:{donation.Id}",
                ExpiresAtUtc: donation.CompletionDeadlineUtc,
                NotificationsEnabled: donor.NotificationsEnabled,
                Language: donor.PreferredLanguage), ct);
    }

    // مهلة الإكمال خلصت: الطلب بيرجع للحكيم يحسمه رفض أو تمديد،
    // من غير رفض تلقائي والمبلغ يفضل محجوز
    private async Task ReturnSuspendedToHakimAsync(Donation donation)
    {
        var ct = CancellationToken.None;
        donation.MarkSuspensionReturned(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);

        // إشارة لحظية: عدد الطابور ما اتغيرش (الطلب كان Pending
        // أصلًا) فتحديث الطابور لوحده ممكن ما يبعتش حاجة، وشاشة
        // المراجعة لازم تعرف إن الطلب رجع للحسم.
        await caseUpdateService.NotifyDonationSuspensionReturnedAsync(
            donation.CaseId, donation.Id, donation.DonorId);

        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        logger.LogInformation(
            "عملية دفع معلّقة رجعت للحكيم بعد مهلة الإكمال {DonationId}", donation.Id);
    }

    private async Task<string?> CaseTitleAsync(Donation donation, CancellationToken ct) =>
        donation.CaseId.HasValue
            ? (await caseRepository.GetByIdAsync(donation.CaseId.Value, ct))?.Title
            : null;

    private async Task BroadcastAsync(
        Notification notification, string type, string eventKey, string? surfaceKey)
    {
        try
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                notification.UserId, notification.Id, notification.Title,
                notification.Message, type, eventKey, surfaceKey, notification.CaseId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث إشعار {NotificationId}", notification.Id);
        }
    }
}
