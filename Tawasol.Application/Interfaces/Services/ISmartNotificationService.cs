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
    string? Language = null,
    // نص الـpush الخارجي الآمن لشاشة القفل لو بيختلف عن نص
    // الإشعار المحفوظ: سبب الرفض كامل جوه التطبيق، واللي
    // بيطلع بره عام من غير سبب ولا مبلغ. بيتحفظ على صف
    // الـoutbox مع القرار، والعامل الخلفي بيبعت بيه.
    string? PushTitle = null,
    string? PushBody = null,
    // مفتاح بانر الرئيسية لنفس الحدث لو له مرشح بانر، لقمع
    // تكرار بادج الجرس مع البانر والشريط على الموبايل.
    string? SurfaceKey = null,
    int? OperationalQueueCount = null);

/// <summary>
/// البوابة الوحيدة قبل أي push: كل مسارات الإرسال الحالية بتعدي
/// من هنا، والمحرك يقرر القناة والتوقيت وبيتسجل القرار على صف
/// الإشعار نفسه (الـoutbox) مع العملية الأصلية في نفس
/// الترانزاكشن. مفيش إرسال هنا: العامل الخلفي بيبعت بعد الحفظ
/// بس. الإشعار المحفوظ الصامت بيفضل موجود دايمًا وبرا سقف
/// الـpush.
/// </summary>
public interface ISmartNotificationService
{
    Task<NotificationDecision> NotifyAsync(
        Notification notification,
        string? deviceToken,
        NotificationEventContext context,
        CancellationToken ct = default);
}
