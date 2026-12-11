using MediatR;
using Tawasol.Application.Common.Models;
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
    IFcmService fcmService,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<RejectPledgeCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RejectPledgeCommand request, CancellationToken ct)
    {
        var pledge = await inKindDonationRepository.GetByIdAsync(request.PledgeId, ct);
        if (pledge == null) return Result<bool>.Failure("Pledge not found.");

        if (pledge.Status != DonationStatus.Pending)
            return Result<bool>.Failure("التعهد ده مش مستني قرار، حالته اتغيرت بالفعل.");

        var item = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
        var @case = item == null ? null : await caseRepository.GetByIdAsync(item.CaseId, ct);

        try
        {
            // 🚀 التعهد المعلّق ماحجزش كمية، فمفيش RevertPledge هنا
            pledge.Reject(request.Reason);
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        await inKindDonationRepository.Update(pledge, ct);
        await unitOfWork.SaveChangesAsync(ct);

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
            createdNotification = notification;

            if (!string.IsNullOrEmpty(donor.DeviceToken))
            {
                await fcmService.SendNotificationAsync(donor.DeviceToken, title, message);
            }
        }

        if (createdNotification != null)
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                createdNotification.UserId, createdNotification.Id,
                createdNotification.Title, createdNotification.Message);
        }

        if (@case != null && item != null)
        {
            // السبب بيتبعت زي ما الحكيم كتبه (أو null لو مفيش سبب)
            await caseUpdateService.NotifyPledgeRejectedAsync(
                @case.Id, item.Id, pledge.Id, pledge.DonorId,
                reason: pledge.RejectionReason, itemName: item.Name, quantity: pledge.Quantity);
        }

        return Result<bool>.Success(true, "تم رفض التعهد.");
    }
}
