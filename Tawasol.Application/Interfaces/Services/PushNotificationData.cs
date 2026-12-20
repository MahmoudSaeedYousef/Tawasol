using Tawasol.Domain.Entities;

namespace Tawasol.Application.Interfaces.Services;

/// <summary>
/// بيانات التنقل اللي بتتبعت مع الـpush في حقل <c>data</c> بتاع FCM، عشان
/// الضغط على الإشعار يودّي للمكان الصح بدل ما يفتح التطبيق وخلاص.
///
/// العقد مع الموبايل:
/// <list type="bullet">
/// <item><c>type</c>: نوع الحدث (ثوابت الكلاس ده).</item>
/// <item><c>target</c>: ‏<c>case</c> لفتح الحالة، أو <c>notifications</c>
/// لقائمة الإشعارات.</item>
/// <item><c>caseId</c>: الحالة المرتبطة لو موجودة.</item>
/// <item><c>notificationId</c>: الإشعار المحفوظ نفسه، عشان الموبايل
/// يعلّمه مقروء عند الضغط.</item>
/// <item><c>eventKey</c>: هوية الواقعة الثابتة (نوع + معرّف الكيان)،
/// و<c>surfaceKey</c>: مفتاح بانر الرئيسية لنفس الحدث لو له مرشح
/// بانر، عشان الموبايل يقمع تكرار البادج مع البانر والشريط من
/// غير ما يكتم حدث مختلف.</item>
/// </list>
///
/// رفض الحالة بيودّي لقائمة الإشعارات مش للحالة: الحالة المرفوضة ممكن
/// ما تبقاش قابلة للفتح أصلًا، وسبب الرفض موجود في نص الإشعار هناك.
/// وأي إشعار من غير حالة (تبرع عام مثلًا) بيودّي للقائمة برضه.
/// </summary>
public static class PushNotificationData
{
    public const string DonationVerified = "donation_verified";
    public const string PledgeAccepted = "pledge_accepted";
    public const string PledgeRejected = "pledge_rejected";
    // الحكيم ألغى تعهدًا كان مقبولًا وحاجز كمية، بسبب مكتوب
    public const string PledgeCancelled = "pledge_cancelled";
    public const string DeliveryConfirmed = "delivery_confirmed";
    public const string CasePublished = "case_published";
    public const string CaseRejected = "case_rejected";
    public const string PledgeReminder = "pledge_reminder";
    public const string PledgeExpired = "pledge_expired";
    public const string DonationReminder = "donation_reminder";
    public const string DonationExpired = "donation_expired";
    public const string DonationRejected = "donation_rejected";
    public const string DonationSuspended = "donation_suspended";
    public const string DonationCompletionReminder = "donation_completion_reminder";
    public const string PledgeProofReminder = "pledge_proof_reminder";
    public const string IdentityApproved = "identity_approved";
    public const string IdentityRejected = "identity_rejected";
    public const string RegistrationApproved = "registration_approved";
    public const string RegistrationRejected = "registration_rejected";
    public const string PasswordResetApproved = "password_reset_approved";
    public const string ReviewQueueHakim = "review_queue_hakim";
    public const string ReviewQueueResearcher = "review_queue_researcher";
    // الحالة اتفتحت تاني بعد رفض التعهد اللي قفلها، لجمهور طابورها
    public const string CaseReopened = "case_reopened";

    public const string TargetCase = "case";
    public const string TargetNotifications = "notifications";

    public static Dictionary<string, string> For(Notification notification, string type)
    {
        // رفض الحالة ورفض التبرع بيودّوا لقائمة الإشعارات: سبب الرفض
        // موجود في نص الإشعار المحفوظ هناك، ومش بيطلع على شاشة القفل.
        var toCase = type != CaseRejected && type != DonationRejected
            && notification.CaseId.HasValue;

        var data = new Dictionary<string, string>
        {
            ["type"] = type,
            ["target"] = toCase ? TargetCase : TargetNotifications,
            ["notificationId"] = notification.Id.ToString(),
        };

        if (notification.CaseId.HasValue)
            data["caseId"] = notification.CaseId.Value.ToString();

        if (!string.IsNullOrEmpty(notification.EventKey))
            data["eventKey"] = notification.EventKey;
        if (!string.IsNullOrEmpty(notification.SurfaceKey))
            data["surfaceKey"] = notification.SurfaceKey;

        return data;
    }
}
