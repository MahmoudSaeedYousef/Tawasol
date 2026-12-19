using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// تذكير إثبات التعهد العيني بعد القبول (قرار محمود 8، 2026-12-19):
// تذكير واحد قبل انتهاء مهلة الـ48 ساعة، والإثبات المتأخر بيتقبل.
// مفيش إلغاء تلقائي لأي تعهد (قرار 9): المعلّق مستني قرار الحكيم
// من غير مهلة، والمقبول ما بيتلغيش لو الإثبات اتأخر. اسم الكلاس
// باقي عشان تسجيل الجدولة ما يتغيرش.
public class PledgeExpirationJob(
    ICaseItemRepository caseItemRepository,
    IInKindDonationRepository inKindDonationRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    ICaseUpdateService caseUpdateService,
    IUnitOfWork unitOfWork,
    ILogger<PledgeExpirationJob> logger) : IInvocable
{
    public async Task Invoke()
    {
        logger.LogInformation(">>> Running PledgeProofReminderJob (no auto-cancel)...");

        var accepted = await inKindDonationRepository.GetAllAsync(
            d => d.Status == DonationStatus.Verified);
        var now = DateTime.UtcNow;

        foreach (var pledge in accepted)
        {
            try
            {
                if (pledge.IsProofReminderDue(now))
                    await SendProofReminderAsync(pledge);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "فشل تذكير إثبات التعهد {PledgeId}", pledge.Id);
            }
        }
    }

    private async Task SendProofReminderAsync(InKindDonation pledge)
    {
        var ct = CancellationToken.None;

        // قفل البند ثم التعهد وإعادة الفحص: إثبات اترفع في النص
        // ما يتبعتلوش تذكير، ونسخة قديمة ما تكتبش فوق حالة جديدة
        await unitOfWork.BeginTransactionAsync(ct);
        await caseItemRepository.GetByIdForUpdateAsync(pledge.CaseItemId, ct);
        var locked = await inKindDonationRepository.GetByIdForUpdateAsync(pledge.Id, ct);
        if (locked == null || !locked.IsProofReminderDue(DateTime.UtcNow))
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return;
        }
        pledge = locked;

        var item = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
        var owningCase = item == null
            ? null
            : await caseItemRepository.GetCaseByItemIdAsync(item.Id, ct);
        var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);

        pledge.MarkProofReminderSent(DateTime.UtcNow);

        if (donor == null)
        {
            await inKindDonationRepository.Update(pledge, ct);
            await unitOfWork.CommitTransactionAsync(ct);
            return;
        }

        var hoursLeft = pledge.ProofDeadline.HasValue
            ? Math.Max(1, (int)Math.Ceiling(
                (pledge.ProofDeadline.Value - DateTime.UtcNow).TotalHours))
            : 0;
        var text = NotificationTemplates.PledgeProofReminder(
            donor.PreferredLanguage, pledge.Quantity, item?.Name ?? "العنصر", hoursLeft);
        var notification = new Notification(donor.Id, text.Title, text.Message, owningCase?.Id);
        await notificationRepository.AddAsync(notification, ct);
        await inKindDonationRepository.Update(pledge, ct);
        await unitOfWork.CommitTransactionAsync(ct);

        try
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                donor.Id, notification.Id, text.Title, text.Message,
                PushNotificationData.PledgeProofReminder,
                $"{PushNotificationData.PledgeProofReminder}:{pledge.Id}",
                $"confirm:{pledge.Id}", notification.CaseId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث إشعار تذكير الإثبات {NotificationId}", notification.Id);
        }

        await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
            new NotificationEventContext(
                PushNotificationData.PledgeProofReminder,
                NotificationRecipientRelation.Pledger,
                NotificationPriority.Personal,
                EventKey: $"{PushNotificationData.PledgeProofReminder}:{pledge.Id}",
                SurfaceKey: $"confirm:{pledge.Id}",
                ExpiresAtUtc: pledge.ProofDeadline,
                NotificationsEnabled: donor.NotificationsEnabled,
                Language: donor.PreferredLanguage), ct);

        logger.LogInformation(
            "اتبعت تذكير إثبات التعهد {PledgeId} وفاضل {Hours} ساعة", pledge.Id, hoursLeft);
    }
}
