using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.RejectCase;

public class RejectCaseCommandHandler(
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<RejectCaseCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RejectCaseCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        var previousStatus = @case.Status.ToString();
        @case.TransitionTo(CaseStatus.Rejected, rejectionReason: request.Reason, actorId: request.RejectedBy); // Pass actorId

        // إشعار المستفيد (صاحب الحالة) بالرفض مع السبب: قبل كده كان الرفض بيعدي
        // من غير ما حد يعرف ليه.
        Notification? createdNotification = null;
        var beneficiary = await userRepository.GetByIdAsync(@case.CreatedBy, ct);

        if (beneficiary != null)
        {
            var text = NotificationTemplates.CaseRejected(
                beneficiary.PreferredLanguage, @case.Title, request.Reason);

            var notification = new Notification(beneficiary.Id, text.Title, text.Message, @case.Id);
            await notificationRepository.AddAsync(notification, ct);
            createdNotification = notification;

            await smartNotifications.NotifyAsync(notification, beneficiary.DeviceToken,
                new NotificationEventContext(
                    PushNotificationData.CaseRejected,
                    NotificationRecipientRelation.CaseOwner,
                    NotificationPriority.Personal,
                    EventKey: $"{PushNotificationData.CaseRejected}:{@case.Id}",
                    NotificationsEnabled: beneficiary.NotificationsEnabled,
                    Language: beneficiary.PreferredLanguage), ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.RejectedBy, request.Reason, @case.Title, ownerId: @case.CreatedBy);

        // الإشعار بيتبعت للشاشات المفتوحة بعد الحفظ فقط
        if (createdNotification != null)
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                createdNotification.UserId, createdNotification.Id,
                createdNotification.Title, createdNotification.Message,
                createdNotification.Type, createdNotification.EventKey,
                createdNotification.SurfaceKey, createdNotification.CaseId);
        }

        // الحالة خرجت من طابور الحكيم: العدد المجمّع يتحدّث على طول
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<bool>.Success(true, "Case rejected successfully.");
    }
}
