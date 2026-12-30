using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.ApproveCase;

public class ApproveCaseCommandHandler(
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    ILogger<ApproveCaseCommandHandler>? logger = null)
    : IRequestHandler<ApproveCaseCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ApproveCaseCommand request, CancellationToken ct)
    {
        // 1. جلب الحالة من الـ Repository (تأكد إن الـ Repository بـ Include لـ VerificationReports لو محتاجها)
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // 2. تحديث الحالة في الـ Domain لـ Published وأنت باشا
        var previousStatus = @case.Status.ToString();
        @case.TransitionTo(CaseStatus.Published, actorId: request.ApprovedBy);
        
        // ⚡ 3. لقطة الذكاء: نجيب آخر تقرير بحث مضاف للحالة عشان نطلع منه ببيانات الباحث
        var latestReport = @case.VerificationReports
            .OrderByDescending(r => r.CreatedAt) // ترتيب تنازلي حسب وقت الإنشاء
            .FirstOrDefault();

        // إشعارات النشر المحفوظة بتتحفظ مع النشر نفسه: صاحب الحالة أولًا
        // (هو صاحب الشأن وكان بيوصله لا شيء)، وباحث آخر تقرير زي ما كان.
        // نفس الحدث ما يوصلش لنفس الشخص مرتين بصفتين: اللي صاحب حالة
        // وباحثها معًا بيوصله واحد بس بصفة صاحب الحالة (الأولوية
        // الأعلى)، واللي نشر بنفسه ما بيتنبهش بصفة مستخدم عادي.
        var createdNotifications = new List<(User Recipient, Notification Notification,
            NotificationRecipientRelation Relation, NotificationPriority Priority)>();
        var notifiedUserIds = new HashSet<Guid>();

        if (@case.CreatedBy != request.ApprovedBy)
        {
            var owner = await userRepository.GetByIdAsync(@case.CreatedBy, ct);
            if (owner != null && notifiedUserIds.Add(owner.Id))
            {
                var ownerText = NotificationTemplates.CasePublishedForOwner(
                    owner.PreferredLanguage, @case.Title);
                var ownerNotification = new Notification(
                    owner.Id, ownerText.Title, ownerText.Message, @case.Id);
                await notificationRepository.AddAsync(ownerNotification, ct);
                createdNotifications.Add((owner, ownerNotification,
                    NotificationRecipientRelation.CaseOwner, NotificationPriority.Personal));
            }
        }

        if (latestReport != null)
        {
            // لقطنا الـ ResearcherId النظيف من آخر تقرير
            var researcher = await userRepository.GetByIdAsync(latestReport.ResearcherId, ct);
            if (researcher != null && notifiedUserIds.Add(researcher.Id))
            {
                var text = NotificationTemplates.CasePublishedForResearcher(
                    researcher.PreferredLanguage, @case.Title);

                var notification = new Notification(researcher.Id, text.Title, text.Message, @case.Id);
                await notificationRepository.AddAsync(notification, ct);
                createdNotifications.Add((researcher, notification,
                    NotificationRecipientRelation.Researcher, NotificationPriority.Operational));
            }
        }

        // 4. حفظ كل التغييرات (تحديث الحالة + إضافة الإشعارات) في وحدة عمل واحدة
        await unitOfWork.SaveChangesAsync(ct);
        logger?.LogInformation("حالة اتنشرت {CaseId} بواسطة {ApprovedBy}", @case.Id, request.ApprovedBy);

        // الـpush بعد الحفظ بس، مش قبله: مفيش تنبيه شبحي عن نشر ما حصلش.
        // وبقرار المحرك: صاحب الحالة شخصي فوري، والباحث تشغيلي مجمّع.
        foreach (var (recipient, notification, relation, priority) in createdNotifications)
        {
            await smartNotifications.NotifyAsync(notification, recipient.DeviceToken,
                new NotificationEventContext(
                    PushNotificationData.CasePublished,
                    relation,
                    priority,
                    EventKey: $"{PushNotificationData.CasePublished}:{@case.Id}",
                    NotificationsEnabled: recipient.NotificationsEnabled,
                    Language: recipient.PreferredLanguage), ct);
        }

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.ApprovedBy, title: @case.Title, ownerId: @case.CreatedBy);

        // النشر نفسه: بث لكل المستخدمين المسجّلين، عشان أي حد عنده التطبيق
        // يعرف إن فيه حالة جديدة نزلت (الحالة بتتحوّل لـ Published هنا)
        await caseUpdateService.NotifyCasePublishedAsync(@case.Id, @case.Title, @case.CreatedBy);

        // إشعارات صاحب الحالة والباحث، بعد الحفظ فقط
        foreach (var (_, notification, _, _) in createdNotifications)
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                notification.UserId, notification.Id, notification.Title, notification.Message,
                notification.Type, notification.EventKey,
                notification.SurfaceKey, notification.CaseId);
        }

        // الحالة خرجت من طابور الحكيم: العدد المجمّع يتحدّث على طول
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<bool>.Success(true, "Case approved and published successfully.");
    }
}