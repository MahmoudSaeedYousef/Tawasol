using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Interfaces.Services;

/// <summary>
/// سياق حدث واحد عند بوابة القرار: نوعه وعلاقة المستلم بيه
/// وأولويته ومفتاح الحدث نفسه، عشان نفس الحدث ما يوصلش مرتين
/// لنفس الشخص بصفتين.
/// </summary>
public sealed record NotificationEventContext(
    string Type,
    NotificationRecipientRelation Relation,
    NotificationPriority Priority,
    string? EventKey = null,
    DateTime? ExpiresAtUtc = null,
    bool AlreadySeen = false,
    bool IsStale = false,
    bool NotificationsEnabled = true,
    bool IsExplicitFollower = false,
    // لغة المستلم المحفوظة: صياغة شاشة القفل بتتكتب بيها من
    // القوالب المركزية. الافتراضي عربي، وأي قيمة مش معروفة
    // بتتطبيع للعربي. مفيش نص قفل بيتبعت من المتصل: الصياغة
    // العامة الآمنة مسؤولية القوالب وحدها.
    string? Language = null);

/// <summary>
/// البوابة الوحيدة قبل أي push: كل مسارات الإرسال الحالية بتعدي
/// من هنا، والمحرك يقرر القناة والتوقيت قبل ما أي حاجة تتبعت.
/// الإشعار المحفوظ الصامت بيفضل موجود دايمًا وبرا سقف الـpush.
/// </summary>
public interface ISmartNotificationService
{
    Task<NotificationDecision> NotifyAsync(
        Notification notification,
        string? deviceToken,
        NotificationEventContext context,
        CancellationToken ct = default);
}
