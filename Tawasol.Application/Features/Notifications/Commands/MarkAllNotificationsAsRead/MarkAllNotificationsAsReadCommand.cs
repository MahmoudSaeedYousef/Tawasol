using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Notifications.Commands.MarkAllNotificationsAsRead;

// تعليم كل إشعارات المستخدم كمقروءة مرة واحدة، ويرجّع عدد اللي اتغيّر فعلاً.
public record MarkAllNotificationsAsReadCommand(Guid UserId) : IRequest<Result<int>>;
