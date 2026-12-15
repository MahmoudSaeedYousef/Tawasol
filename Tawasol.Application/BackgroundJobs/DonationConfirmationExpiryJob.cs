using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// مهلة تأكيد التعهد المالي: تذكير عند ٤٨ ساعة، تذكير أخير في آخر ٦ ساعات،
// وتحرير لما الـ٧٢ ساعة تخلص. القرار نفسه في الدومين (NextReminderAction)،
// والجوب بس بينفذه. كل تذكير بيتبعت مرة واحدة (العلامات على صف التبرع).
public class DonationConfirmationExpiryJob(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    ICaseUpdateService caseUpdateService,
    IUnitOfWork unitOfWork,
    ILogger<DonationConfirmationExpiryJob> logger) : IInvocable
{
    public async Task Invoke()
    {
        logger.LogInformation(">>> Running DonationConfirmationExpiryJob...");

        var pending = await donationRepository.GetByStatusAsync(DonationStatus.Pending);
        var now = DateTime.UtcNow;

        foreach (var donation in pending)
        {
            // كل تعهد لوحده: فشل واحد مايوقفش الباقي
            try
            {
                switch (donation.NextReminderAction(now))
                {
                    case DonationReminderAction.FirstReminder:
                        await SendReminderAsync(donation, isFinal: false);
                        break;

                    case DonationReminderAction.FinalReminder:
                        await SendReminderAsync(donation, isFinal: true);
                        break;

                    case DonationReminderAction.Expire:
                        await ReleaseExpiredAsync(donation);
                        break;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "فشل معالجة مهلة التعهد {DonationId}", donation.Id);
            }
        }
    }

    // تذكير للمتعهد: المبلغ والحالة والوقت الباقي
    private async Task SendReminderAsync(Donation donation, bool isFinal)
    {
        var ct = CancellationToken.None;

        // تبرع الضيف مالوش حساب، فمفيش حد يتبعتله تذكير
        var donor = donation.DonorId.HasValue
            ? await userRepository.GetByIdAsync(donation.DonorId.Value, ct)
            : null;
        if (donor == null)
        {
            // مفيش مستخدم يتبعتله: بنعلّم التعهد عشان الجوب مايفضلش يحاول كل ساعة
            donation.MarkReminderSent(isFinal);
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        var caseTitle = donation.CaseId.HasValue
            ? (await caseRepository.GetByIdAsync(donation.CaseId.Value, ct))?.Title
            : null;

        var hoursLeft = donation.HoursLeftToConfirm(DateTime.UtcNow);
        var title = isFinal ? "آخر تذكير: تعهدك هيتلغي قريب" : "تذكير: تعهدك مستني تأكيد التحويل";
        var message = $"تعهدك بـ ({donation.Amount}) جنيه"
                      + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" على حالة «{caseTitle}»")
                      + $" لسه مستني تأكيد وصول التحويل، وفاضل {hoursLeft} ساعة وبعدها هيتلغي تلقائياً."
                      + (isFinal ? " لو حوّلت فعلاً ابعت الإيصال أو كلّم فريق واصل." : " لو مش هتقدر تكمّل كلّم فريق واصل.");

        var notification = new Notification(donor.Id, title, message, donation.CaseId);
        await notificationRepository.AddAsync(notification, ct);

        donation.MarkReminderSent(isFinal);
        await unitOfWork.SaveChangesAsync(ct);

        try
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(donor.Id, notification.Id, title, message,
                PushNotificationData.DonationReminder,
                $"{PushNotificationData.DonationReminder}:{donation.Id}:{(isFinal ? "final" : "first")}",
                $"confirm:{donation.Id}", notification.CaseId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث إشعار التذكير {NotificationId}", notification.Id);
        }

        await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
            new NotificationEventContext(
                PushNotificationData.DonationReminder,
                NotificationRecipientRelation.Pledger,
                isFinal ? NotificationPriority.Critical : NotificationPriority.Personal,
                EventKey: $"{PushNotificationData.DonationReminder}:{donation.Id}:{(isFinal ? "final" : "first")}",
                SurfaceKey: $"confirm:{donation.Id}",
                ExpiresAtUtc: donation.ConfirmDeadline,
                NotificationsEnabled: donor.NotificationsEnabled), ct);

        logger.LogInformation("اتبعت تذكير {Kind} للتعهد {DonationId} وفاضل {Hours} ساعة",
            isFinal ? "أخير" : "أول", donation.Id, hoursLeft);
    }

    // تحرير التعهد بعد انتهاء المهلة: بيرجع المبلغ للمتبقي ويبلغ المتعهد
    private async Task ReleaseExpiredAsync(Donation stale)
    {
        var ct = CancellationToken.None;
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // قفل صف التبرع وإعادة الفحص: لو الحكيم أكد في نفس اللحظة، اللي خد
            // القفل الأول بيكسب والتاني بيلاقي الحالة اتغيرت ويسيب
            var donation = await donationRepository.GetByIdForUpdateAsync(stale.Id, ct);
            if (donation == null || donation.Status != DonationStatus.Pending
                || !donation.IsExpired(DateTime.UtcNow))
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return;
            }

            donation.Reject("انتهت مهلة تأكيد التحويل.");

            Case? owningCase = null;
            if (donation.CaseId.HasValue)
            {
                owningCase = await caseRepository.GetByIdForUpdateAsync(donation.CaseId.Value, ct);

                // تبرع الضيف محجوز في المتعهد بيه زي المسجل، فبيتحرر بنفس
                // الطريقة. والمزامنة من المعلّق الأول عشان حجز قديم مش في
                // العمود مايبوّظش التحرير.
                if (owningCase is not null)
                {
                    var pledged = await donationRepository.SumPendingByCaseAsync(owningCase.Id, ct);
                    owningCase.SetPledgedAmount(pledged);
                    owningCase.ReleasePledge(donation.Amount ?? 0);
                }
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // إشعار المتعهد بالتحرير
            // تبرع الضيف مالوش حساب، فمفيش حد يتبعتله تذكير
        var donor = donation.DonorId.HasValue
            ? await userRepository.GetByIdAsync(donation.DonorId.Value, ct)
            : null;
            if (donor != null)
            {
                var title = "اتلغى تعهدك";
                var message = $"تعهدك بـ ({donation.Amount}) جنيه"
                              + (owningCase == null ? string.Empty : $" على حالة «{owningCase.Title}»")
                              + " اتلغى لأن التحويل ماتأكدش خلال المهلة. لو حوّلت فعلاً كلّم فريق واصل.";

                var notification = new Notification(donor.Id, title, message, donation.CaseId);
                await notificationRepository.AddAsync(notification, ct);
                await unitOfWork.SaveChangesAsync(ct);

                await caseUpdateService.NotifyNotificationCreatedAsync(donor.Id, notification.Id, title, message,
                PushNotificationData.DonationExpired,
                $"{PushNotificationData.DonationExpired}:{donation.Id}",
                null, notification.CaseId);

                await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
                    new NotificationEventContext(
                        PushNotificationData.DonationExpired,
                        NotificationRecipientRelation.Pledger,
                        NotificationPriority.Personal,
                        EventKey: $"{PushNotificationData.DonationExpired}:{donation.Id}",
                        NotificationsEnabled: donor.NotificationsEnabled), ct);
            }

            // الشاشات المفتوحة: المبلغ رجع للمتبقي
            await caseUpdateService.NotifyDonationRejectedAsync(
                donation.CaseId, donation.Id, donation.RejectionReason, donation.DonorId, donation.Amount ?? 0);

            logger.LogInformation("اتحرر التعهد {DonationId} بعد انتهاء المهلة", donation.Id);
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            logger.LogError(ex, "فشل تحرير التعهد {DonationId}", stale.Id);
        }
    }
}
