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
    // نص شاشة القفل لو مختلف عن المحفوظ: سبب الرفض كامل جوه
    // التطبيق، واللي بيطلع بره عام من غير سبب ولا مبلغ.
    string? PushTitle = null,
    string? PushBody = null,
    int? OperationalQueueCount = null);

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
