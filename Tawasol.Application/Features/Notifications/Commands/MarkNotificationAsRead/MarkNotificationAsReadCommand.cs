using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Notifications.Commands.MarkNotificationAsRead;

// تعليم إشعار واحد كمقروء. المستخدم جاي من التوكن، والإشعار من المسار.
public record MarkNotificationAsReadCommand(Guid UserId, Guid NotificationId) : IRequest<Result<bool>>;
