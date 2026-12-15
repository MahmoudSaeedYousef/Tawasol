using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Notifications;

namespace Tawasol.Application.Features.Notifications.Queries.GetNotificationPreferences;

// التفضيلات المفصلة من الحساب: تصنيفات وهدوء وفوري/ملخص.
// السويتش العام لوحده لسه على /preference القديم عشان النسخ
// القديمة من التطبيق ما تتكسرش.
public record GetNotificationPreferencesQuery(Guid UserId)
    : IRequest<Result<NotificationPreferencesDto>>;
