using MediatR;
using Tawasol.Application.Common.Models;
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
    IFcmService fcmService,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<AcceptPledgeCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(AcceptPledgeCommand request, CancellationToken ct)
    {
        var pledge = await inKindDonationRepository.GetByIdAsync(request.PledgeId, ct);
        if (pledge == null) return Result<bool>.Failure("Pledge not found.");

        if (pledge.Status != DonationStatus.Pending)
            return Result<bool>.Failure("التعهد ده مش مستني قرار، حالته اتغيرت بالفعل.");

        var item = await caseItemRepository.GetByIdAsync(pledge.CaseItemId, ct);
        if (item == null) return Result<bool>.Failure("Case item not found.");

        var @case = await caseRepository.GetByIdAsync(item.CaseId, ct);
        if (@case == null) return Result<bool>.Failure("Case not found.");

        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // 🚀 الكمية بتتحجز في البند هنا بس، بعد قبول الحكيم
            item.Pledge(pledge.Quantity);
            caseItemRepository.Update(item);

            pledge.Verify();
            await inKindDonationRepository.Update(pledge, ct);

            var donor = await userRepository.GetByIdAsync(pledge.DonorId, ct);
            Notification? createdNotification = null;
            if (donor != null)
            {
                var title = "تم قبول تعهدك";
                var message = $"تم قبول تعهدك بـ ({pledge.Quantity}) من «{item.Name}». شكراً لك، وهنتواصل معاك لترتيب التسليم.";

                var notification = new Notification(donor.Id, title, message, @case.Id);
                await notificationRepository.AddAsync(notification, ct);
                createdNotification = notification;

                if (!string.IsNullOrEmpty(donor.DeviceToken))
                {
                    await fcmService.SendNotificationAsync(donor.DeviceToken, title, message);
                }
            }

            await unitOfWork.CommitTransactionAsync(ct);

            if (createdNotification != null)
            {
                await caseUpdateService.NotifyNotificationCreatedAsync(
                    createdNotification.UserId, createdNotification.Id,
                    createdNotification.Title, createdNotification.Message);
            }

            // اسم المتبرع واسم البند: بيتحطوا في نسخة الحدث اللي بتروح للحكيم
            // وللمتبرع بس، مش لمجموعة الحالة
            await caseUpdateService.NotifyPledgeAcceptedAsync(
                @case.Id, item.Id, pledge.Id, pledge.DonorId,
                donor?.FullName, item.Name, pledge.Quantity);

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
