using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Commands.MarkNotificationAsRead;

public class MarkNotificationAsReadCommandHandler(
    INotificationRepository notificationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<MarkNotificationAsReadCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(MarkNotificationAsReadCommand request, CancellationToken ct)
    {
        var notification = await notificationRepository.GetByIdAsync(request.NotificationId, ct);

        // نفس الرد لو الإشعار مش موجود أو مش بتاع المستخدم ده:
        // مبنقولش لحد إن فيه إشعار بالـ id ده عند حد تاني.
        if (notification == null || notification.UserId != request.UserId)
            return Result<bool>.Failure("Notification not found.");

        if (notification.IsRead)
            return Result<bool>.Success(true, "Notification already read.");

        notification.MarkAsRead();
        await unitOfWork.SaveChangesAsync(ct);

        // بادج وقائمة باقي أجهزة نفس الحساب يتحدثوا صامت
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyNotificationReadChangedAsync(
                request.UserId, request.NotificationId);

        return Result<bool>.Success(true, "Notification marked as read.");
    }
}
