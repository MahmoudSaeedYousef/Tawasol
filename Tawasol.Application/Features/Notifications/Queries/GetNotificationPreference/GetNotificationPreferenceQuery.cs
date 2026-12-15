using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Notifications.Queries.GetNotificationPreference;

// الموبايل بيقرا التفضيل من الحساب عند الدخول، عشان إطفاء من جهاز تاني
// يبان على الجهاز ده كمان (السويتش والبادج والشريط).
public record GetNotificationPreferenceQuery(Guid UserId) : IRequest<Result<bool>>;
