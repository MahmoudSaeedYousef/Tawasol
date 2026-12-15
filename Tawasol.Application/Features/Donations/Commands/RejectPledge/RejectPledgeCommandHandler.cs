using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.RejectPledge;

public class RejectPledgeCommandHandler(
    IInKindDonationRepository inKindDonationRepository,
    ICaseItemRepository caseItemRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<RejectPledgeCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RejectPledgeCommand request, CancellationToken ct)
    {
        var known = await inKindDonationRepository.GetByIdAsync(request.PledgeId, ct);
        if (known == null) return Result<bool>.Failure("Pledge not found.");

        // نفس ترتيب القفل: البند ثم التعهد. الرفض بيحرر كمية معلّقة، فمن غير
        // القفل ممكن يسبق قبولاً متزامناً أو يقرأ تعهداً اتقبل خلاص.
        await unitOfWork.BeginTransactionAsync(ct);

        CaseItem? item;
        InKindDonation pledge;
        Case? @case;
        try
        {
            item = await caseItemRepository.GetByIdForUpdateAsync(known.CaseItemId, ct);

            var locked = await inKindDonationRepository.GetByIdForUpdateAsync(request.PledgeId, ct);
            if (locked == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Pledge not found.");
            }
            pledge = locked;

            if (pledge.Status != DonationStatus.Pending)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("التعهد ده مش مستني قرار، حالته اتغيرت بالفعل.");
            }

            @case = item == null ? null : await caseRepository.GetByIdAsync(item.CaseId, ct);

            // 🚀 التعهد المعلّق ماحجزش كمية، فمفيش RevertPledge هنا
            pledge.Reject(request.Reason);

            await inKindDonationRepository.Update(pledge, ct);
            await unitOfWork.CommitTransactionAsync(ct);
        }
        catch (DomainException ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure(ex.Message);
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Reject pledge failed: {ex.Message}");
        }

        var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);
        Notification? createdNotification = null;
        if (donor != null)
        {
            var itemName = item?.Name ?? "العنصر";
            var title = "تم رفض تعهدك";
            var message = $"تم رفض تعهدك بـ ({pledge.Quantity}) من «{itemName}»."
                          + (string.IsNullOrWhiteSpace(pledge.RejectionReason)
                              ? " لو حابب تعرف السبب كلّم فريق واصل."
                              : $" السبب: {pledge.RejectionReason}");

            var notification = new Notification(donor.Id, title, message, item?.CaseId);
            await notificationRepository.AddAsync(notification, ct);
            await unitOfWork.SaveChangesAsync(ct);
            createdNotification = notification;

            await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
                new NotificationEventContext(
                    PushNotificationData.PledgeRejected,
                    NotificationRecipientRelation.Pledger,
                    NotificationPriority.Personal,
                    EventKey: $"{PushNotificationData.PledgeRejected}:{pledge.Id}",
                    SurfaceKey: $"returned:{pledge.Id}",
                    NotificationsEnabled: donor.NotificationsEnabled), ct);
        }

        if (createdNotification != null)
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                createdNotification.UserId, createdNotification.Id,
                createdNotification.Title, createdNotification.Message,
                createdNotification.Type, createdNotification.EventKey,
                createdNotification.SurfaceKey, createdNotification.CaseId);
        }

        if (@case != null && item != null)
        {
            // السبب بيتبعت زي ما الحكيم كتبه (أو null لو مفيش سبب)
            await caseUpdateService.NotifyPledgeRejectedAsync(
                @case.Id, item.Id, pledge.Id, pledge.DonorId,
                reason: pledge.RejectionReason, itemName: item.Name, quantity: pledge.Quantity);
        }

        // التعهد خرج من طابور الحكيم: العدد المجمّع يتحدّث على طول
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<bool>.Success(true, "تم رفض التعهد.");
    }
}
