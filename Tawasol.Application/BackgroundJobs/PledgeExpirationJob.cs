using Coravel.Invocable;
using Microsoft.Extensions.Logging;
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
    IFcmService fcmService,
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

        var item = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
        var owningCase = item == null ? null : await caseItemRepository.GetCaseByItemIdAsync(item.Id, ct);
        var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);

        if (donor == null)
        {
            // مفيش مستخدم يتبعتله: بنعلّم التعهد عشان الجوب مايفضلش يحاول كل ساعة
            pledge.MarkReminderSent(isFinal);
            await inKindDonationRepository.Update(pledge, ct);
            await unitOfWork.SaveChangesAsync(ct);
            logger.LogWarning("متبرع التعهد {PledgeId} مش موجود، اتخطى التذكير", pledge.Id);
            return;
        }

        var hoursLeft = Math.Max(1, (int)Math.Ceiling(
            (pledge.CreatedAt.AddHours(CancellationHours) - DateTime.UtcNow).TotalHours));

        var itemName = item?.Name ?? "العنصر";
        var caseTitle = owningCase?.Title;

        var title = isFinal ? "آخر تذكير: تعهدك هيتلغي قريب" : "تذكير: تعهدك لسه تحت المراجعة";
        var message = $"تعهدك بـ ({pledge.Quantity}) من «{itemName}»"
                      + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" على حالة «{caseTitle}»")
                      + $" لسه تحت المراجعة، وفاضل {hoursLeft} ساعة وبعدها هيتلغي تلقائياً."
                      + (isFinal
                          ? " سلّمه في أقرب وقت أو كلّم فريق واصل."
                          : " تقدر تلغي التعهد من شاشة تعهداتي لو مش هتقدر تكمّل.");

        var notification = new Notification(donor.Id, title, message, owningCase?.Id);
        await notificationRepository.AddAsync(notification, ct);

        pledge.MarkReminderSent(isFinal);
        await inKindDonationRepository.Update(pledge, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // الشاشة المفتوحة تعرف إن فيه إشعار جديد من غير refresh
        try
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(donor.Id, notification.Id, title, message);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث الإشعار {NotificationId} للمتبرع", notification.Id);
        }

        // البوش بعد الحفظ: لو فشل، التذكير محفوظ والعلامة اتسجلت فمش هيتكرر
        if (!string.IsNullOrEmpty(donor.DeviceToken))
        {
            await fcmService.SendNotificationAsync(donor.DeviceToken, title, message);
        }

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
            // 🚀 التعهد المعلّق مابيحجزش كمية في البند من الأصل (الحجز بيحصل بعد
            // قبول الحكيم)، فمفيش كمية نرجّعها هنا. بنجيب البند لاسمه في الإشعار بس.
            var item = await caseItemRepository.GetByIdAsync(donation.CaseItemId, ct);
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
                var title = "تحديث حالة التعهد";
                var message = $"التعهد الخاص بك لـ ({itemName}) بعدد ({donation.Quantity}) تم إلغاؤه تلقائياً لعدم التسليم خلال 48 ساعة. نرجو أن تكون بخير.";

                // خط الدفاع المعماري لكسر لغم الـ TKey Compilation
                Guid donorId = donor.Id;

                var notification = new Notification(donorId, title, message, owningCase?.Id);
                await notificationRepository.AddAsync(notification, ct);

                if (!string.IsNullOrEmpty(donor.DeviceToken))
                {
                    await fcmService.SendNotificationAsync(donor.DeviceToken, title, message);
                }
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
