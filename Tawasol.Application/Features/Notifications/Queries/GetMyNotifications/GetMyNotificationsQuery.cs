using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Notifications.Queries.GetMyNotifications;

// إشعار واحد زي ما الموبايل بيستلمه: النص والحالة، ومعاهم هوية
// الواقعة الثابتة. Type وEventKey بيفرّقوا واقعة عن واقعة شبهها
// على نفس الحالة، وSurfaceKey هو مفتاح بانر الرئيسية لنفس الحدث
// لو له مرشح بانر، فالموبايل يقمع تكرار بادج الجرس مع البانر
// والشريط لنفس الحدث بس. صفوف قديمة قبل الهوية بترجع null
// وبتتحسب في البادج زي ما هي، من غير قمع تخميني.
public record NotificationDto(
    Guid Id,
    string Title,
    string Message,
    bool IsRead,
    DateTime CreatedAt,
    Guid? CaseId,
    string? Type,
    string? EventKey,
    string? SurfaceKey,
    // وجهة الضغطة ومعرّف الطلب نفسه، محسوبة من النوع ومفتاح
    // الحدث بنفس قاعدة PushNotificationData، عشان قائمة
    // الإشعارات في الموبايل والويب تودّي لمكان الإجراء
    // («أثري» على الطلب المعلّق مثلًا) مش لصفحة الحالة.
    // إضافية في آخر الـDTO فالنسخ القديمة بتتجاهلها.
    string Target,
    Guid? DonationId,
    Guid? PledgeId);

public record GetMyNotificationsQuery(Guid UserId)
    : IRequest<Result<IEnumerable<NotificationDto>>>;
