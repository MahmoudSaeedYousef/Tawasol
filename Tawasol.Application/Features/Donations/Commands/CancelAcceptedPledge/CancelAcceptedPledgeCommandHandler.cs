using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.CancelAcceptedPledge;

// مراية RejectPledgeCommandHandler في الشكل والقفل والإشعار، بفرقين:
// التعهد هنا مقبول وحاجز كمية فبتتحرر، والسبب إلزامي.
public class CancelAcceptedPledgeCommandHandler(
    IInKindDonationRepository inKindDonationRepository,
    ICaseItemRepository caseItemRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository,
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<CancelAcceptedPledgeCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(CancelAcceptedPledgeCommand request, CancellationToken ct)
    {
        // السبب إلزامي: بيتفحص قبل أي قراءة أو تعديل
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<bool>.Failure("سبب إلغاء التعهد لازم يتكتب.");

        var known = await inKindDonationRepository.GetByIdAsync(request.PledgeId, ct);
        if (known == null) return Result<bool>.Failure("Pledge not found.");

        // نفس ترتيب القفل في القبول والرفض والتسليم: البند ثم التعهد،
        // عشان إلغاء متزامن مع تسليم ما يحررش كمية اتسلمت ولا العكس.
        await unitOfWork.BeginTransactionAsync(ct);

        CaseItem? item;
        InKindDonation pledge;
        Case? @case;
        int releasedQuantity;
        try
        {
            item = await caseItemRepository.GetByIdForUpdateAsync(known.CaseItemId, ct);
            if (item == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Case item not found.");
            }

            var locked = await inKindDonationRepository.GetByIdForUpdateAsync(request.PledgeId, ct);
            if (locked == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("Pledge not found.");
            }
            pledge = locked;

            if (pledge.Status == DonationStatus.Pending)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("التعهد ده لسه مستني قرار، إلغاؤه بيكون بالرفض مش من هنا.");
            }

            if (pledge.Status != DonationStatus.Verified)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("التعهد ده مش مقبول، حالته اتغيرت بالفعل.");
            }

            @case = await caseRepository.GetByIdAsync(item.CaseId, ct);

            // Quantity هي غير المسلّمة بس (التسليم الجزئي بيصغّرها)،
            // فالتحرير هنا ما بيلمسش الجزء المسلّم ولا FulfilledAmount.
            // RevertPledge بيرجع البند Available لو نزل عن الهدف، فالبند
            // اللي اكتملت تغطيته (Pledged) بيفتح لتعهدات جديدة فورًا.
            // الحالة نفسها ما بتتقفلش بالتغطية العينية أصلًا (بتفضل
            // Published وبتتكمل بالتسليم الكامل بس)، فمفيش إعادة فتح
            // لحالة هنا.
            releasedQuantity = pledge.Quantity;
            item.RevertPledge(releasedQuantity);
            caseItemRepository.Update(item);

            pledge.CancelByHakim(request.Reason);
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
            return Result<bool>.Failure($"Cancel accepted pledge failed: {ex.Message}");
        }

        var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);
        Notification? createdNotification = null;
        if (donor != null)
        {
            var itemName = item?.Name ?? "العنصر";
            var text = NotificationTemplates.PledgeCancelledByHakim(
                donor.PreferredLanguage, releasedQuantity, itemName,
                pledge.RejectionReason);

            var notification = new Notification(donor.Id, text.Title, text.Message, item?.CaseId);
            await notificationRepository.AddAsync(notification, ct);
            await unitOfWork.SaveChangesAsync(ct);
            createdNotification = notification;

            // الخارجي عبر محرك الإشعارات الذكية وقواعده، زي الرفض بالظبط
            await smartNotifications.NotifyAsync(notification, donor.DeviceToken,
                new NotificationEventContext(
                    PushNotificationData.PledgeCancelled,
                    NotificationRecipientRelation.Pledger,
                    NotificationPriority.Personal,
                    EventKey: $"{PushNotificationData.PledgeCancelled}:{pledge.Id}",
                    SurfaceKey: $"returned:{pledge.Id}",
                    NotificationsEnabled: donor.NotificationsEnabled,
                    Language: donor.PreferredLanguage), ct);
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
            // نفس حدث إلغاء المتعهد، والسبب في نسخة الحكيم والمتعهد بس
            await caseUpdateService.NotifyPledgeCancelledAsync(
                @case.Id, item.Id, pledge.Id, pledge.DonorId,
                itemName: item.Name, quantity: releasedQuantity,
                reason: pledge.RejectionReason);
        }

        return Result<bool>.Success(true, "تم إلغاء التعهد وتحرير الكمية المحجوزة.");
    }
}
