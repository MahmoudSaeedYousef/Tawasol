using MediatR;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Queries.GetMyNotifications;

public class GetMyNotificationsQueryHandler(INotificationRepository notificationRepository)
    : IRequestHandler<GetMyNotificationsQuery, Result<IEnumerable<NotificationDto>>>
{
    public async Task<Result<IEnumerable<NotificationDto>>> Handle(
        GetMyNotificationsQuery request, CancellationToken ct)
    {
        var notifications = await notificationRepository.GetByUserIdAsync(request.UserId, ct);
        var dtos = notifications.Select(n =>
        {
            var (donationId, pledgeId) =
                PushNotificationData.EntityIdsFor(n.Type, n.EventKey);
            return new NotificationDto(
                n.Id, n.Title, n.Message, n.IsRead, n.CreatedAt,
                n.CaseId, n.Type, n.EventKey, n.SurfaceKey,
                PushNotificationData.TargetFor(n.Type, n.CaseId),
                donationId, pledgeId);
        }).ToList();
        return Result<IEnumerable<NotificationDto>>.Success(dtos);
    }
}
