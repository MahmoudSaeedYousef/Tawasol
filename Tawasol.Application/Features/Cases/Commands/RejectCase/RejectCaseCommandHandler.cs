using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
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
    IFcmService fcmService,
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
            var title = "تم رفض حالتك";
            var message = $"الحالة «{@case.Title}» اترفضت. السبب: {request.Reason}";

            var notification = new Notification(beneficiary.Id, title, message, @case.Id);
            await notificationRepository.AddAsync(notification, ct);
            createdNotification = notification;

            if (!string.IsNullOrEmpty(beneficiary.DeviceToken))
            {
                await fcmService.SendNotificationAsync(beneficiary.DeviceToken, title, message,
                    PushNotificationData.For(notification, PushNotificationData.CaseRejected));
            }
        }

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.RejectedBy, request.Reason, @case.Title);

        // الإشعار بيتبعت للشاشات المفتوحة بعد الحفظ فقط
        if (createdNotification != null)
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                createdNotification.UserId, createdNotification.Id,
                createdNotification.Title, createdNotification.Message);
        }

        // الحالة خرجت من طابور الحكيم: العدد المجمّع يتحدّث على طول
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<bool>.Success(true, "Case rejected successfully.");
    }
}
