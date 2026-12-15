using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.AcceptPledge;

public class AcceptPledgeCommandHandler(
    IInKindDonationRepository inKindDonationRepository,
    ICaseItemRepository caseItemRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<AcceptPledgeCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(AcceptPledgeCommand request, CancellationToken ct)
    {
        // قراءة أولية عشان نعرف البند بس؛ القرار نفسه بيتبني على قراءة
        // مقفولة جوه الترانزاكشن تحت.
        var known = await inKindDonationRepository.GetByIdAsync(request.PledgeId, ct);
        if (known == null) return Result<bool>.Failure("Pledge not found.");

        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // ترتيب قفل ثابت في كل المسارات: البند الأول وبعده التعهد، عشان
            // قبولان متزامنان ما يحجزوش الكمية مرتين ولا يعملوا deadlock.
            var item = await caseItemRepository.GetByIdForUpdateAsync(known.CaseItemId, ct);
            if (item == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Case item not found.");
            }

            var pledge = await inKindDonationRepository.GetByIdForUpdateAsync(request.PledgeId, ct);
            if (pledge == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Pledge not found.");
            }

            if (pledge.Status != DonationStatus.Pending)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("التعهد ده مش مستني قرار، حالته اتغيرت بالفعل.");
            }

            var @case = await caseRepository.GetByIdAsync(item.CaseId, ct);
            if (@case == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Case not found.");
            }

            // 🚀 الكمية بتتحجز في البند هنا بس، بعد قبول الحكيم
            item.Pledge(pledge.Quantity);
            caseItemRepository.Update(item);

            pledge.Verify();
            await inKindDonationRepository.Update(pledge, ct);

            var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);
            Notification? createdNotification = null;
            if (donor != null)
            {
                var text = NotificationTemplates.PledgeAccepted(
                    donor.PreferredLanguage, pledge.Quantity, item.Name);

                var notification = new Notification(donor.Id, text.Title, text.Message, @case.Id);
                await notificationRepository.AddAsync(notification, ct);
                createdNotification = notification;

                await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
                    new NotificationEventContext(
                        PushNotificationData.PledgeAccepted,
                        NotificationRecipientRelation.Pledger,
                        NotificationPriority.Personal,
                        EventKey: $"{PushNotificationData.PledgeAccepted}:{pledge.Id}",
                        SurfaceKey: $"proof:{pledge.Id}",
                        NotificationsEnabled: donor.NotificationsEnabled,
                        Language: donor.PreferredLanguage), ct);
            }

            await unitOfWork.CommitTransactionAsync(ct);

            if (createdNotification != null)
            {
                await caseUpdateService.NotifyNotificationCreatedAsync(
                    createdNotification.UserId, createdNotification.Id,
                    createdNotification.Title, createdNotification.Message,
                createdNotification.Type, createdNotification.EventKey,
                createdNotification.SurfaceKey, createdNotification.CaseId);
            }

            // اسم المتبرع واسم البند: بيتحطوا في نسخة الحدث اللي بتروح للحكيم
            // وللمتبرع بس، مش لمجموعة الحالة
            await caseUpdateService.NotifyPledgeAcceptedAsync(
                @case.Id, item.Id, pledge.Id, pledge.DonorId,
                donor?.FullName, item.Name, pledge.Quantity);

            // التعهد خرج من طابور الحكيم: العدد المجمّع يتحدّث على طول
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            return Result<bool>.Success(true, "تم قبول التعهد وحجز الكمية في البند.");
        }
        catch (DomainException ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure(ex.Message);
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Accept pledge failed: {ex.Message}");
        }
    }
}
