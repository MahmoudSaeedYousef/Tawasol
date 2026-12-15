using Coravel.Invocable;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.BackgroundJobs;

// دورة حياة التعهد العيني المعلق: تذكير للمتبرع عند 24 ساعة، تذكير أخير عند 44 ساعة،
// وإلغاء تلقائي بعد 48 ساعة. كل تذكير بيتبعت مرة واحدة بس (العلامة على صف التعهد).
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
    private const int CancellationHours = 48;
    private const int ReminderAfterHours = 24;
    private const int FinalReminderAfterHours = 44;

    public async Task Invoke()
    {
        logger.LogInformation(">>> Running PledgeExpirationJob (Quantity-Aware)...");

        var pendingPledges = await inKindDonationRepository.GetAllAsync(d => d.Status == DonationStatus.Pending);
        var now = DateTime.UtcNow;

        foreach (var pledge in pendingPledges)
        {
            // كل تعهد لوحده: فشل واحد مايوقفش باقي التعهدات
            try
            {
                var age = now - pledge.CreatedAt;

                // الاعتماد على وقت إنشاء التعهد نفسه (كل متبرع مستقل بوقت تعهده)
                if (age >= TimeSpan.FromHours(CancellationHours))
                {
                    // ضمانة: مفيش تعهد بيتلغي من غير تذكير. لو الجوب كان واقف وتعدّى الـ48
                    // من غير أي تذكير، بنبعت التذكير الأخير في التشغيل ده والإلغاء بعده بساعة.
                    if (!pledge.ReminderSentAt.HasValue && !pledge.FinalReminderSentAt.HasValue)
                    {
                        await SendReminderAsync(pledge, isFinal: true);
                        continue;
                    }

                    await ProcessExpiredDonationAsync(pledge);
                }
                else if (age >= TimeSpan.FromHours(FinalReminderAfterHours))
                {
                    // قرب الوقت يخلص: التذكير الأخير بس، ومن غير ما يتبعت تذكير 24 ساعة وراه
                    await SendReminderAsync(pledge, isFinal: true);
                }
                else if (age >= TimeSpan.FromHours(ReminderAfterHours))
                {
                    await SendReminderAsync(pledge, isFinal: false);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "فشل معالجة التعهد {PledgeId} في جوب انتهاء التعهدات", pledge.Id);
            }
        }
    }

    // تذكير فعلي للمتبرع: اسم البند والكمية والوقت الباقي، وبيظهر في شاشة الإشعارات.
    private async Task SendReminderAsync(InKindDonation pledge, bool isFinal)
    {
        // مرة واحدة بس لكل نوع تذكير، حتى لو الجوب اشتغل عشر مرات
        if (isFinal ? pledge.FinalReminderSentAt.HasValue : pledge.ReminderSentAt.HasValue)
            return;

        var ct = CancellationToken.None;

        // قفل البند ثم التعهد وإعادة قراءة الحالة: التذكير كان بيحدّث صف
        // التعهد كله من نسخة قديمة، فممكن يكتب فوق قبول حصل في النص
        // ويرجع التعهد معلّقاً. دلوقتي لو الحالة اتغيرت بنتخطى التذكير.
        await unitOfWork.BeginTransactionAsync(ct);
        await caseItemRepository.GetByIdForUpdateAsync(pledge.CaseItemId, ct);
        var lockedPledge = await inKindDonationRepository.GetByIdForUpdateAsync(pledge.Id, ct);
        if (lockedPledge == null || lockedPledge.Status != DonationStatus.Pending
            || (isFinal ? lockedPledge.FinalReminderSentAt.HasValue : lockedPledge.ReminderSentAt.HasValue))
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return;
        }
        pledge = lockedPledge;

        var item = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
        var owningCase = item == null ? null : await caseItemRepository.GetCaseByItemIdAsync(item.Id, ct);
        var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);

        if (donor == null)
        {
            // مفيش مستخدم يتبعتله: بنعلّم التعهد عشان الجوب مايفضلش يحاول كل ساعة
            pledge.MarkReminderSent(isFinal);
            await inKindDonationRepository.Update(pledge, ct);
            await unitOfWork.CommitTransactionAsync(ct);
            logger.LogWarning("متبرع التعهد {PledgeId} مش موجود، اتخطى التذكير", pledge.Id);
            return;
        }

        var hoursLeft = Math.Max(1, (int)Math.Ceiling(
            (pledge.CreatedAt.AddHours(CancellationHours) - DateTime.UtcNow).TotalHours));

        var itemName = item?.Name ?? "العنصر";
        var caseTitle = owningCase?.Title;

        var text = NotificationTemplates.PledgeReminder(
            donor.PreferredLanguage, isFinal, pledge.Quantity, itemName,
            caseTitle, hoursLeft);

        var notification = new Notification(donor.Id, text.Title, text.Message, owningCase?.Id);
        await notificationRepository.AddAsync(notification, ct);

        pledge.MarkReminderSent(isFinal);
        await inKindDonationRepository.Update(pledge, ct);
        await unitOfWork.CommitTransactionAsync(ct);

        // الشاشة المفتوحة تعرف إن فيه إشعار جديد من غير refresh
        try
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(donor.Id, notification.Id, text.Title, text.Message,
                PushNotificationData.PledgeReminder,
                $"{PushNotificationData.PledgeReminder}:{pledge.Id}:{(isFinal ? "final" : "first")}",
                $"confirm:{pledge.Id}", notification.CaseId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث الإشعار {NotificationId} للمتبرع", notification.Id);
        }

        // التذكير الأخير حرج (ميعاد قرب يخلص) فيكسر الهدوء
        // والسقف، والأول شخصي بيخضع لهما. القرار قبل أي إرسال.
        await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
            new NotificationEventContext(
                PushNotificationData.PledgeReminder,
                NotificationRecipientRelation.Pledger,
                isFinal ? NotificationPriority.Critical : NotificationPriority.Personal,
                EventKey: $"{PushNotificationData.PledgeReminder}:{pledge.Id}:{(isFinal ? "final" : "first")}",
                SurfaceKey: $"confirm:{pledge.Id}",
                ExpiresAtUtc: pledge.CreatedAt.AddHours(CancellationHours),
                NotificationsEnabled: donor.NotificationsEnabled,
                Language: donor.PreferredLanguage), ct);

        logger.LogInformation("اتبعت تذكير {Kind} للتعهد {PledgeId} وفاضل {Hours} ساعة",
            isFinal ? "أخير" : "24 ساعة", pledge.Id, hoursLeft);
    }

    private async Task ProcessExpiredDonationAsync(InKindDonation donation)
    {
        // استخدام الـ CancellationToken الافتراضي للـ Background Worker
        var ct = CancellationToken.None;
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // قفل البند ثم التعهد وإعادة فحص الحالة جوه الترانزاكشن: تعهد
            // اتقبل للتو ما يترفضش من الجوب، ونسخة قديمة ما تكتبش فوقه.
            var item = await caseItemRepository.GetByIdForUpdateAsync(donation.CaseItemId, ct);

            var locked = await inKindDonationRepository.GetByIdForUpdateAsync(donation.Id, ct);
            if (locked == null || locked.Status != DonationStatus.Pending)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                logger.LogInformation(
                    "تخطى انتهاء التعهد {PledgeId}: حالته اتغيرت قبل ما الجوب يقفله", donation.Id);
                return;
            }
            donation = locked;

            // 🚀 التعهد المعلّق مابيحجزش كمية في البند من الأصل (الحجز بيحصل بعد
            // قبول الحكيم)، فمفيش كمية نرجّعها هنا. البند لاسمه في الإشعار بس.
            if (item == null)
            {
                logger.LogWarning($"Case item {donation.CaseItemId} not found for expired donation {donation.Id}");
            }

            // الحالة صاحبة البند، عشان الإشعار يتمسح معاها لو اتحذفت
            var owningCase = item == null ? null : await caseItemRepository.GetCaseByItemIdAsync(item.Id, ct);

            // إلغاء/رفض حركة التبرع العيني دي بالتحديد
            donation.Reject();
            await inKindDonationRepository.Update(donation, ct);

            // إشعار المتبرع المتأخر بأدب
            var donor = await userRepository.GetByIdAsync(donation.DonorId, ct);
            if (donor != null)
            {
                var itemName = item?.Name ?? "عنصر";
                // التعهد كان مستني قبول الحكيم، فالنص بيشرح انتهاء
                // المهلة من غير لوم على تسليم ما اتطلبش أصلًا.
                var text = NotificationTemplates.PledgeExpired(
                    donor.PreferredLanguage, itemName, donation.Quantity);

                // خط الدفاع المعماري لكسر لغم الـ TKey Compilation
                Guid donorId = donor.Id;

                var notification = new Notification(donorId, text.Title, text.Message, owningCase?.Id);
                await notificationRepository.AddAsync(notification, ct);

                await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
                    new NotificationEventContext(
                        PushNotificationData.PledgeExpired,
                        NotificationRecipientRelation.Pledger,
                        NotificationPriority.Personal,
                        EventKey: $"{PushNotificationData.PledgeExpired}:{donation.Id}",
                        NotificationsEnabled: donor.NotificationsEnabled,
                Language: donor.PreferredLanguage), ct);
            }

            await unitOfWork.CommitTransactionAsync(ct);
            logger.LogInformation($"Successfully expired pending pledge {donation.Id} (quantity {donation.Quantity}, no quantity was reserved)");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            logger.LogError(ex, $"Failed to process expired donation {donation.Id}");
        }
    }
}
