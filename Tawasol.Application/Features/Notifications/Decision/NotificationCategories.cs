using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Notifications.Decision;

/// <summary>
/// خريطة الحدث لتصنيف التفضيلات اللي بيحكمه. نفس الحدث ممكن يقع
/// في تصنيفين حسب صفة المستلم: نشر الحالة شخصي لصاحبها، وطابور
/// مراجعة للباحث، وعام للمتابع. والتذكير الأخير حرج بأولويته
/// مهما كان نوعه، فبيعدي كتم التذكيرات والهدوء والسقف.
/// </summary>
public static class NotificationCategories
{
    public static NotificationCategory For(
        string? type,
        NotificationPriority priority,
        NotificationRecipientRelation relation)
    {
        if (priority == NotificationPriority.Critical)
            return NotificationCategory.Critical;

        switch (type)
        {
            case PushNotificationData.ReviewQueueHakim:
            case PushNotificationData.ReviewQueueResearcher:
                return NotificationCategory.ReviewQueue;
            case PushNotificationData.PledgeReminder:
            case PushNotificationData.DonationReminder:
                return NotificationCategory.Reminders;
            case PushNotificationData.CasePublished:
                return relation switch
                {
                    NotificationRecipientRelation.CaseOwner
                        => NotificationCategory.Personal,
                    NotificationRecipientRelation.Researcher
                        or NotificationRecipientRelation.Hakim
                        => NotificationCategory.ReviewQueue,
                    _ => NotificationCategory.General
                };
            case PushNotificationData.DonationVerified:
            case PushNotificationData.DonationRejected:
            case PushNotificationData.PledgeAccepted:
            case PushNotificationData.PledgeRejected:
            case PushNotificationData.PledgeCancelled:
            case PushNotificationData.PledgeExpired:
            case PushNotificationData.DonationExpired:
            case PushNotificationData.DeliveryConfirmed:
            case PushNotificationData.CaseRejected:
            case PushNotificationData.IdentityApproved:
            case PushNotificationData.IdentityRejected:
                return NotificationCategory.Personal;
            case PushNotificationData.CaseReopened:
                // جمهور الطابور اختار يهتم بالحالة دي بنفسه، فإعادة
                // فتحها إشعار عام يخضع لتفضيلات العام والسقف والهدوء
                return NotificationCategory.General;
        }

        // نوع مش معروف: الأولوية هي الحكم، عشان حدث جديد ما يفلتش
        // من التفضيلات ولا يزحم تصنيف غلط.
        return priority switch
        {
            NotificationPriority.Operational => NotificationCategory.ReviewQueue,
            NotificationPriority.Social or NotificationPriority.Noise
                => NotificationCategory.General,
            _ => NotificationCategory.Personal
        };
    }
}
