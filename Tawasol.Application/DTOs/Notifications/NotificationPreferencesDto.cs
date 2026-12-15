using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.DTOs.Notifications;

/// <summary>
/// تفضيلات إشعارات الحساب زي ما الموبايل بيقراها ويكتبها.
/// <c>CriticalEnabled</c> دايمًا true وراجعة للعرض بس: الحرج ما
/// بيُكتمش من التصنيفات، والسويتش العام (<c>Enabled</c>) هو اللي
/// بيوقفه لو المستخدم قفل الإشعارات كلها. ساعات الهدوء بتوقيت
/// القاهرة، وبداية = نهاية معناها الهدوء مقفول.
/// </summary>
public record NotificationPreferencesDto(
    bool Enabled,
    bool CriticalEnabled,
    bool PersonalEnabled,
    bool RemindersEnabled,
    bool ReviewQueueEnabled,
    bool GeneralEnabled,
    int QuietStartHour,
    int QuietEndHour,
    string DeliveryMode)
{
    public const string Instant = "instant";
    public const string Summary = "summary";

    public static NotificationPreferencesDto From(User user) => new(
        user.NotificationsEnabled,
        CriticalEnabled: true,
        user.NotificationPersonalEnabled,
        user.NotificationRemindersEnabled,
        user.NotificationReviewQueueEnabled,
        user.NotificationGeneralEnabled,
        user.NotificationQuietStartHour,
        user.NotificationQuietEndHour,
        user.NotificationDeliveryMode == NotificationDeliveryMode.Summary
            ? Summary
            : Instant);

    public bool TryParseDeliveryMode(out NotificationDeliveryMode mode)
    {
        mode = DeliveryMode?.Trim().ToLowerInvariant() switch
        {
            Instant => NotificationDeliveryMode.Instant,
            Summary => NotificationDeliveryMode.Summary,
            _ => (NotificationDeliveryMode)(-1)
        };
        return Enum.IsDefined(mode);
    }
}
