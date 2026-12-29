using Tawasol.Domain.Entities;

namespace Tawasol.Application.Interfaces.Services;

/// <summary>
/// بيانات التنقل اللي بتتبعت مع الـpush في حقل <c>data</c> بتاع FCM، عشان
/// الضغط على الإشعار يودّي للمكان الصح بدل ما يفتح التطبيق وخلاص.
///
/// العقد مع الموبايل:
/// <list type="bullet">
/// <item><c>type</c>: نوع الحدث (ثوابت الكلاس ده).</item>
/// <item><c>target</c>: مكان الإجراء المطلوب — <c>athry</c> لصفحة
/// «أثري» (تبرع/تعهد صاحب الإشعار نفسه)، <c>case</c> لفتح الحالة،
/// <c>review</c> لمراجعة الحكيم، <c>researcher</c> لمهام الباحث،
/// <c>account</c> لحسابي، أو <c>notifications</c> لقائمة الإشعارات.</item>
/// <item><c>caseId</c>: الحالة المرتبطة لو موجودة، و<c>donationId</c>/
/// <c>pledgeId</c>: الطلب نفسه عشان «أثري» تفتح عليه وتميّزه.</item>
/// <item><c>notificationId</c>: الإشعار المحفوظ نفسه، عشان الموبايل
/// يعلّمه مقروء عند الضغط.</item>
/// <item><c>eventKey</c>: هوية الواقعة الثابتة (نوع + معرّف الكيان)،
/// و<c>surfaceKey</c>: مفتاح بانر الرئيسية لنفس الحدث لو له مرشح
/// بانر، عشان الموبايل يقمع تكرار البادج مع البانر والشريط من
/// غير ما يكتم حدث مختلف.</item>
/// </list>
///
/// إشعارات التبرع والتعهد بتودّي «أثري» مش صفحة الحالة: الإجراء
/// (رفع المرفق الناقص، إثبات التعهد، معرفة الحسم) مكانه طلب صاحب
/// الإشعار نفسه هناك، وصفحة الحالة ما فيهاش الإجراء ده. رفض الحالة
/// بيودّي لقائمة الإشعارات: الحالة المرفوضة ممكن ما تبقاش قابلة
/// للفتح أصلًا، وسبب الرفض موجود في نص الإشعار هناك.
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
    public const string TargetAthry = "athry";
    public const string TargetReview = "review";
    public const string TargetResearcher = "researcher";
    public const string TargetAccount = "account";

    // أنواع إجراءها في «أثري» على طلب صاحب الإشعار نفسه.
    // الرفض والإلغاء والانتهاء مش هنا: مفيش إجراء بعدهم، وسبب
    // الرفض موجود في نص الإشعار المحفوظ ومش بيطلع على شاشة
    // القفل ولا في «أثري»، فوجهتهم قائمة الإشعارات.
    private static readonly HashSet<string> DonationAthryTypes = new()
    {
        DonationVerified, DonationSuspended,
        DonationCompletionReminder, DonationReminder,
    };

    private static readonly HashSet<string> PledgeAthryTypes = new()
    {
        PledgeAccepted, PledgeReminder,
        PledgeProofReminder, DeliveryConfirmed,
    };

    /// <summary>
    /// وجهة الإشعار حسب نوعه: مكان الإجراء المطلوب، مش الحالة
    /// المرتبطة. نوع غير معروف (قديم أو جديد لسه ما اتصنفش) بيقع
    /// على السلوك القديم: الحالة لو موجودة، وإلا القائمة.
    /// </summary>
    public static string TargetFor(string? type, Guid? caseId) => type switch
    {
        _ when type != null && (DonationAthryTypes.Contains(type)
            || PledgeAthryTypes.Contains(type)) => TargetAthry,
        CasePublished or CaseReopened => TargetCase,
        ReviewQueueHakim => TargetReview,
        ReviewQueueResearcher => TargetResearcher,
        IdentityApproved or IdentityRejected => TargetAccount,
        CaseRejected or RegistrationApproved or RegistrationRejected
            or PasswordResetApproved or DonationRejected or DonationExpired
            or PledgeRejected or PledgeCancelled or PledgeExpired
            => TargetNotifications,
        _ => caseId.HasValue ? TargetCase : TargetNotifications,
    };

    /// <summary>
    /// معرّف التبرع/التعهد صاحب الإشعار، مستخرج من مفتاح الحدث
    /// الثابت (<c>type:&lt;id&gt;[:...]</c>) اللي كل مرسل بيحطه أصلًا،
    /// فمفيش عمود جديد ولا migration. بيرجع null لو النوع مش
    /// تبرع/تعهد أو المفتاح مش شايل معرّف صالح.
    /// </summary>
    public static (Guid? DonationId, Guid? PledgeId) EntityIdsFor(
        string? type, string? eventKey)
    {
        if (type == null || string.IsNullOrEmpty(eventKey))
            return (null, null);
        var parts = eventKey.Split(':');
        if (parts.Length < 2 || !Guid.TryParse(parts[1], out var id))
            return (null, null);
        if (DonationAthryTypes.Contains(type)) return (id, null);
        if (PledgeAthryTypes.Contains(type)) return (null, id);
        return (null, null);
    }

    public static Dictionary<string, string> For(Notification notification, string type)
    {
        var (donationId, pledgeId) = EntityIdsFor(type, notification.EventKey);
        var data = new Dictionary<string, string>
        {
            ["type"] = type,
            ["target"] = TargetFor(type, notification.CaseId),
            ["notificationId"] = notification.Id.ToString(),
        };

        if (notification.CaseId.HasValue)
            data["caseId"] = notification.CaseId.Value.ToString();
        if (donationId.HasValue)
            data["donationId"] = donationId.Value.ToString();
        if (pledgeId.HasValue)
            data["pledgeId"] = pledgeId.Value.ToString();

        if (!string.IsNullOrEmpty(notification.EventKey))
            data["eventKey"] = notification.EventKey;
        if (!string.IsNullOrEmpty(notification.SurfaceKey))
            data["surfaceKey"] = notification.SurfaceKey;

        return data;
    }
}
