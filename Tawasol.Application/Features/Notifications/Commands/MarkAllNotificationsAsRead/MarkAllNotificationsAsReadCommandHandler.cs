using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Commands.MarkAllNotificationsAsRead;

public class MarkAllNotificationsAsReadCommandHandler(
    INotificationRepository notificationRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<MarkAllNotificationsAsReadCommand, Result<int>>
{
    public async Task<Result<int>> Handle(MarkAllNotificationsAsReadCommand request, CancellationToken ct)
    {
        var notifications = await notificationRepository.GetByUserIdAsync(request.UserId, ct);

        // بنعلّم غير اللي لسه مقروء، عشان ما نكتبش SaveChanges من غير داعي.
        var unread = notifications.Where(n => !n.IsRead).ToList();

        if (unread.Count == 0)
            return Result<int>.Success(0, "No unread notifications.");

        foreach (var notification in unread)
            notification.MarkAsRead();

        await unitOfWork.SaveChangesAsync(ct);

        return Result<int>.Success(unread.Count, $"{unread.Count} notifications marked as read.");
    }
}
