using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Notifications;

namespace Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreferences;

// حفظ التفضيلات المفصلة على الحساب مرة واحدة: الموبايل بيبعت
// الحالة الكاملة، والرد هو اللي اتحفظ فعلًا.
public record UpdateNotificationPreferencesCommand(
    Guid UserId,
    NotificationPreferencesDto Preferences)
    : IRequest<Result<NotificationPreferencesDto>>;
