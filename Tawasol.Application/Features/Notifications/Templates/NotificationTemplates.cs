using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Notifications.Templates;

/// <summary>نص إشعار جاهز: عنوان وجسم، من غير أي منطق إرسال.</summary>
public sealed record NotificationText(string Title, string Message);

/// <summary>
/// قوالب نص الإشعارات المركزية: كل أنواع الإشعارات بتتكتب هنا بس،
/// بعربي مصري وإنجليزي حسب لغة المستخدم المحفوظة على حسابه، بدل
/// نصوص مبعثرة عند كل موقع إنشاء.
///
/// لكل حدث صياغتين مختلفتين قصدًا:
/// <list type="bullet">
/// <item><b>المحفوظة جوه التطبيق</b> (دوال الحدث نفسها): فيها التفاصيل
/// كاملة — المبلغ، سبب الرفض، اسم الحالة والبند — لأنها ما بتتشافش
/// غير بعد فتح التطبيق والدخول للحساب.</item>
/// <item><b>شاشة القفل</b> (<see cref="LockScreen"/>): صياغة عامة آمنة
/// من نوع الحدث ولغته بس، من غير مبالغ ولا أسباب رفض ولا أسماء حالات
/// أو أشخاص، والتفاصيل جوه التطبيق. دي الصياغة الوحيدة اللي بتطلع
/// في الـpush الخارجي، حتى لو النوع مش معروف بترجع لصياغة عامة بدل
/// ما تسرب نص المحفوظ.</item>
/// </list>
///
/// الاستثناء الوحيد لصياغة القفل العددية: طابورا المراجعة، نصهما
/// أعداد وفئات عامة بس («٥ تبرعات بانتظار المراجعة») من غير أسماء،
/// فبيطلع زي ما هو من <see cref="ReviewQueueMessage"/>.
/// </summary>
public static class NotificationTemplates
{
    private static bool En(string? language) => UserLanguage.IsEnglish(language);

    // ===== صياغة شاشة القفل الآمنة =====

    /// <summary>
    /// نص الـpush الخارجي لنوع حدث ولغة: عام وآمن دايمًا. مفيش
    /// باراميترز تفصيلية هنا قصدًا، فمستحيل مبلغ أو سبب أو اسم
    /// يتسرب لشاشة القفل من الطريق ده.
    /// </summary>
    public static NotificationText LockScreen(string? type, string? language)
    {
        var en = En(language);
        return type switch
        {
            PushNotificationData.DonationVerified => en
                ? new("Update on your donation",
                    "There's an update on your donation. Open Wasel to see the details.")
                : new("تحديث على تبرعك",
                    "فيه تحديث على تبرعك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.DonationRejected => en
                ? new("Update on your donation",
                    "There's an update on your donation. Open Wasel to see the details.")
                : new("تحديث على تبرعك",
                    "فيه تحديث على تبرعك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.DonationReminder => en
                ? new("Reminder about your pledge",
                    "Your pledge is still waiting. Open Wasel to see the details and deadline.")
                : new("تذكير بتعهدك",
                    "تعهدك لسه مستني، راجع التفاصيل والميعاد داخل التطبيق."),
            PushNotificationData.DonationExpired => en
                ? new("Update on your pledge",
                    "There's an update on your pledge. Open Wasel to see the details.")
                : new("تحديث على تعهدك",
                    "فيه تحديث على تعهدك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.PledgeAccepted => en
                ? new("Update on your pledge",
                    "There's an update on your pledge. Open Wasel to see the details.")
                : new("تحديث على تعهدك",
                    "فيه تحديث على تعهدك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.PledgeRejected => en
                ? new("Update on your pledge",
                    "There's an update on your pledge. Open Wasel to see the details.")
                : new("تحديث على تعهدك",
                    "فيه تحديث على تعهدك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.PledgeCancelled => en
                ? new("Update on your pledge",
                    "There's an update on your pledge. Open Wasel to see the details.")
                : new("تحديث على تعهدك",
                    "فيه تحديث على تعهدك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.PledgeReminder => en
                ? new("Reminder about your pledge",
                    "Your pledge is still waiting. Open Wasel to see the details and deadline.")
                : new("تذكير بتعهدك",
                    "تعهدك لسه مستني، راجع التفاصيل والميعاد داخل التطبيق."),
            PushNotificationData.PledgeExpired => en
                ? new("Update on your pledge",
                    "There's an update on your pledge. Open Wasel to see the details.")
                : new("تحديث على تعهدك",
                    "فيه تحديث على تعهدك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.DeliveryConfirmed => en
                ? new("Delivery update",
                    "There's an update on a delivery you took part in. Open Wasel to see the details.")
                : new("تحديث على التسليم",
                    "فيه تحديث على تسليم شاركت فيه، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.CasePublished => en
                ? new("Case update",
                    "There's an update on a case. Open Wasel to see the details.")
                : new("تحديث على حالة",
                    "فيه تحديث على حالة، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.CaseRejected => en
                ? new("Update on your case",
                    "There's an update on your case. Open Wasel to see the details.")
                : new("تحديث على حالتك",
                    "فيه تحديث على حالتك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.IdentityApproved => en
                ? new("Identity verification update",
                    "There's an update on your identity verification. Open Wasel to see the details.")
                : new("تحديث على تأكيد الهوية",
                    "فيه تحديث على تأكيد هويتك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.IdentityRejected => en
                ? new("Identity verification update",
                    "There's an update on your identity verification. Open Wasel to see the details.")
                : new("تحديث على تأكيد الهوية",
                    "فيه تحديث على تأكيد هويتك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.DonationSuspended => en
                ? new("Update on your donation",
                    "Your donation payment needs one more attachment. Open Wasel to see what's needed.")
                : new("تحديث على تبرعك",
                    "عملية دفع تبرعك محتاجة مرفق يكملها، راجع الناقص داخل التطبيق."),
            PushNotificationData.DonationCompletionReminder => en
                ? new("Reminder about your donation",
                    "Your donation payment is still waiting for the missing attachment. Open Wasel to complete it.")
                : new("تذكير بتبرعك",
                    "عملية دفع تبرعك لسه مستنية المرفق الناقص، كمّله من داخل التطبيق."),
            PushNotificationData.PledgeProofReminder => en
                ? new("Reminder about your pledge",
                    "Your accepted pledge still needs its proof photo. Open Wasel to upload it.")
                : new("تذكير بتعهدك",
                    "تعهدك المقبول لسه محتاج صورة الإثبات، ارفعها من داخل التطبيق."),
            PushNotificationData.RegistrationApproved => en
                ? new("Your Wasel account update",
                    "There's an update on your account approval. Open Wasel to see the details.")
                : new("تحديث على حسابك في واصل",
                    "فيه تحديث على موافقة حسابك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.RegistrationRejected => en
                ? new("Your Wasel account update",
                    "There's an update on your account approval. Open Wasel to see the details.")
                : new("تحديث على حسابك في واصل",
                    "فيه تحديث على موافقة حسابك، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.PasswordResetApproved => en
                ? new("Password reset update",
                    "There's an update on your password reset request. Open Wasel to see the details.")
                : new("تحديث على طلب كلمة السر",
                    "فيه تحديث على طلب تعيين كلمة سر جديدة، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.CaseReopened => en
                ? new("A case reopened for donations",
                    "A case you queued for reopened. Open Wasel to see the details.")
                : new("حالة اتفتحت للتبرع تاني",
                    "حالة كنت واقف في طابورها اتفتحت تاني، راجع التفاصيل داخل التطبيق."),
            PushNotificationData.ReviewQueueHakim => en
                ? new("Hakim review queue",
                    "Items are waiting for your review. Open Wasel to see them.")
                : new(HakimQueueTitle,
                    "فيه حاجات مستنية مراجعتك، راجعها داخل التطبيق."),
            PushNotificationData.ReviewQueueResearcher => en
                ? new("Research requests waiting",
                    "Research requests are waiting for you. Open Wasel to see them.")
                : new(ResearcherQueueTitle,
                    "فيه طلبات بحث مستنياك، راجعها داخل التطبيق."),
            _ => en
                ? new("New update in Wasel",
                    "Open Wasel to see the details.")
                : new("تحديث جديد في واصل",
                    "افتح واصل عشان تشوف التفاصيل."),
        };
    }

    /// <summary>
    /// ملخص مجمع لعدة إشعارات مؤجلة: العدد بس، من غير عنوان آخر
    /// إشعار (العنوان ممكن يكون فيه اسم حالة أو سبب).
    /// </summary>
    public static NotificationText GroupedSummary(int count, string? language) =>
        En(language)
            ? new($"You have {count} new updates",
                "Open Wasel to see the details.")
            : new($"عندك {count} تحديثات جديدة",
                "افتح واصل عشان تشوف التفاصيل.");

    // ===== النصوص المحفوظة جوه التطبيق (بالتفاصيل) =====

    public static NotificationText DonationVerified(
        string? language, decimal? amount, int points) =>
        En(language)
            ? new("Your donation is confirmed! 🎉",
                $"Thank you! We received your donation of {amount} EGP and added {points} impact points to your account.")
            : new("تم تأكيد تبرعك بنجاح! 🎉",
                $"شكراً لك! تم استلام تبرعك بقيمة {amount} جنيه، وإضافة {points} نقطة أثر إلى حسابك.");

    public static NotificationText DonationRejected(
        string? language, string? rejectionReason) =>
        En(language)
            ? new("Your donation was not accepted",
                string.IsNullOrWhiteSpace(rejectionReason)
                    ? "Check the donation details in the app."
                    : $"Reason: {rejectionReason}")
            : new("تم رفض تبرعك",
                string.IsNullOrWhiteSpace(rejectionReason)
                    ? "راجع تفاصيل التبرع داخل التطبيق."
                    : $"سبب الرفض: {rejectionReason}");

    public static NotificationText PledgeAccepted(
        string? language, int quantity, string itemName) =>
        En(language)
            ? new("Your pledge was accepted",
                $"Your pledge of ({quantity}) of “{itemName}” was accepted. Thank you, we'll be in touch to arrange delivery.")
            : new("تم قبول تعهدك",
                $"تم قبول تعهدك بـ ({quantity}) من «{itemName}». شكراً لك، وهنتواصل معاك لترتيب التسليم.");

    public static NotificationText PledgeRejected(
        string? language, int quantity, string itemName, string? rejectionReason) =>
        En(language)
            ? new("Your pledge was not accepted",
                $"Your pledge of ({quantity}) of “{itemName}” was not accepted."
                + (string.IsNullOrWhiteSpace(rejectionReason)
                    ? " If you'd like to know why, talk to the Wasel team."
                    : $" Reason: {rejectionReason}"))
            : new("تم رفض تعهدك",
                $"تم رفض تعهدك بـ ({quantity}) من «{itemName}»."
                + (string.IsNullOrWhiteSpace(rejectionReason)
                    ? " لو حابب تعرف السبب كلّم فريق واصل."
                    : $" السبب: {rejectionReason}"));

    // إلغاء الحكيم لتعهد كان مقبولًا: السبب إلزامي وبيظهر للمتعهد هنا
    // وفي تعهداته (RejectionReason)، والكمية هي المحررة غير المسلّمة.
    public static NotificationText PledgeCancelledByHakim(
        string? language, int quantity, string itemName, string? reason) =>
        En(language)
            ? new("Your accepted pledge was cancelled",
                $"Your accepted pledge of ({quantity}) of \u201c{itemName}\u201d was cancelled by the Wasel team."
                + (string.IsNullOrWhiteSpace(reason) ? "" : $" Reason: {reason}"))
            : new("تم إلغاء تعهدك المقبول",
                $"تم إلغاء تعهدك المقبول بـ ({quantity}) من «{itemName}» من فريق واصل."
                + (string.IsNullOrWhiteSpace(reason) ? "" : $" السبب: {reason}"));

    public static NotificationText DeliveryConfirmed(
        string? language, int quantity, string itemName, int points) =>
        En(language)
            ? new("Delivery confirmed! 🎉",
                $"Thank you! ({quantity}) of your “{itemName}” donation was delivered to the family. You earned {points} impact points!")
            : new("تم تأكيد التسليم! 🎉",
                $"شكراً لك! تم تسليم ({quantity}) من تبرعك لـ '{itemName}' إلى مستحقيها بنجاح. لقد حصلت على {points} نقطة أثر!");

    public static NotificationText CasePublishedForOwner(
        string? language, string caseTitle) =>
        En(language)
            ? new("Your case is published 🎉",
                $"Your case '{caseTitle}' is published and open for donations.")
            : new("حالتك اتنشرت 🎉",
                $"حالتك '{caseTitle}' اتنشرت وبقت متاحة للتبرعات.");

    public static NotificationText CasePublishedForResearcher(
        string? language, string caseTitle) =>
        En(language)
            ? new("The case is published! 🎉",
                $"The case you researched in the field, '{caseTitle}', is now open for donations.")
            : new("تم نشر الحالة بنجاح! 🎉",
                $"الحالة التي قمت ببحثها ميدانياً '{caseTitle}' أصبحت متاحة الآن للتبرعات.");

    public static NotificationText CaseRejected(
        string? language, string caseTitle, string reason) =>
        En(language)
            ? new("Your case was not accepted",
                $"The case “{caseTitle}” was not accepted. Reason: {reason}")
            : new("تم رفض حالتك",
                $"الحالة «{caseTitle}» اترفضت. السبب: {reason}");

    // المرحلة الأولى: إضافة الحالات للباحث والحكيم بس
    // (PhaseOneCaseCreationPolicy)، فالنص ما يوعدش المستخدم العادي
    // إنه يبعت حالة، وبيوجّهه لـ«بلّغ عن حالة» الخفيفة. لما العلم
    // يتقلب وترجع الإضافة للكل، الصياغة القديمة ترجع لوحدها.
    public static NotificationText IdentityApproved(string? language) =>
        PhaseOneCaseCreationPolicy.StaffOnly
            ? En(language)
                ? new("Your identity is verified",
                    "Your identity is verified. Thank you. "
                    + "If you know a family that needs help, you can report their case through \u201cReport a case\u201d.")
                : new("تم تأكيد هويتك",
                    "هويتك اتأكدت، شكراً ليك. "
                    + "ولو تعرف أسرة محتاجة مساعدة، تقدر تبلّغ عن حالتها من «بلّغ عن حالة».")
            : En(language)
                ? new("Your identity is verified",
                    "Your identity is verified, and you can submit your case now.")
                : new("تم تأكيد هويتك",
                    "هويتك اتأكدت، وتقدر تبعت حالتك دلوقتي.");

    public static NotificationText IdentityRejected(
        string? language, string? rejectionReason) =>
        En(language)
            ? new("Your ID photo needs a re-upload",
                string.IsNullOrWhiteSpace(rejectionReason)
                    ? "Your ID photo wasn't accepted. Please upload a clearer photo."
                    : $"Your ID photo wasn't accepted. Reason: {rejectionReason} Please upload a clearer photo.")
            : new("صورة البطاقة محتاجة إعادة رفع",
                string.IsNullOrWhiteSpace(rejectionReason)
                    ? "صورة البطاقة ما اتقبلتش، ارفع صورة تانية أوضح."
                    : $"صورة البطاقة ما اتقبلتش. سبب الرفض: {rejectionReason} ارفع صورة تانية أوضح.");

    /// <summary>
    /// تذكير تعهد عيني لسه تحت المراجعة: التعهد مستني قبول الحكيم،
    /// فالنص ما يطلبش تسليم حاجة لسه ما اتقبلتش.
    /// </summary>
    public static NotificationText PledgeReminder(
        string? language, bool isFinal, int quantity, string itemName,
        string? caseTitle, int hoursLeft) =>
        En(language)
            ? new(isFinal
                    ? "Reminder: your pledge is still under review"
                    : "Reminder: your pledge is still under review",
                $"Your pledge of ({quantity}) of “{itemName}”"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" for the case “{caseTitle}”")
                + " is still under review by the Hakim."
                + (isFinal
                    ? " If anything is unclear, talk to the Wasel team."
                    : " You can cancel the pledge from My Pledges if you can't go ahead."))
            : new(isFinal
                    ? "تذكير: تعهدك لسه تحت المراجعة"
                    : "تذكير: تعهدك لسه تحت المراجعة",
                $"تعهدك بـ ({quantity}) من «{itemName}»"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" على حالة «{caseTitle}»")
                + " لسه تحت مراجعة الحكيم."
                + (isFinal
                    ? " لو فيه حاجة مش واضحة كلّم فريق واصل."
                    : " تقدر تلغي التعهد من شاشة تعهداتي لو مش هتقدر تكمّل."));

    /// <summary>
    /// انتهاء تعهد عيني ما اتقبلش في المهلة: التعهد كان مستني قبول
    /// الحكيم أصلًا، فالنص بيشرح من غير لوم للمتعهد على تسليم
    /// ما اتطلبش منه.
    /// </summary>
    public static NotificationText PledgeExpired(
        string? language, string itemName, int quantity) =>
        En(language)
            ? new("Your pledge has expired",
                $"Your pledge of ({quantity}) of “{itemName}” expired because it wasn't reviewed within 48 hours, so it was cancelled automatically. "
                + "This isn't on you — if you'd still like to help, you can pledge again from the case page. We hope you're well.")
            : new("انتهت مهلة تعهدك",
                $"تعهدك بـ ({quantity}) من «{itemName}» انتهت مهلته من غير ما يتراجع خلال 48 ساعة، فاتلغى تلقائياً. "
                + "ده مش تقصير منك، ولو لسه حابب تساعد تقدر تتعهد تاني من صفحة الحالة. نرجو أن تكون بخير.");

    // تذكير متبرع لسه ما رفعش إيصال (طلب قديم): مفيش انتهاء
    // تلقائي، والنص بيطلب الإيصال بس من غير تهديد بإلغاء
    public static NotificationText DonationReminder(
        string? language, bool isFinal, decimal? amount,
        string? caseTitle, int hoursLeft) =>
        En(language)
            ? new("Reminder: your donation is waiting for the receipt",
                $"Your donation of ({amount}) EGP"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" for the case “{caseTitle}”")
                + " is still waiting for the transfer receipt so the Hakim can confirm it."
                + " If you already transferred, upload the receipt or talk to the Wasel team.")
            : new("تذكير: تبرعك مستني الإيصال",
                $"تبرعك بـ ({amount}) جنيه"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" على حالة «{caseTitle}»")
                + " لسه مستني إيصال التحويل عشان الحكيم يأكده."
                + " لو حوّلت فعلاً ارفع الإيصال أو كلّم فريق واصل.");

    public static NotificationText DonationSuspended(
        string? language, string? missingReason, int completionHours) =>
        En(language)
            ? new("Your donation payment is on hold for a missing attachment",
                $"The Hakim put your donation payment on hold. What's needed: {missingReason} "
                + $"Please upload it within {completionHours} hours and the request will go back to the Hakim. "
                + "Your amount stays reserved meanwhile.")
            : new("عملية دفع تبرعك متعلّقة لنقص مرفقات",
                $"الحكيم علّق عملية دفع تبرعك. الناقص: {missingReason} "
                + $"ارفع المطلوب خلال {completionHours} ساعة والطلب هيرجع للحكيم يأكده أو يرفضه. "
                + "مبلغك يفضل محجوز طول التعليق.");

    public static NotificationText DonationCompletionReminder(
        string? language, string? missingReason, int hoursLeft) =>
        En(language)
            ? new("Reminder: complete your donation attachment",
                $"Your donation payment is still on hold. What's needed: {missingReason} "
                + $"About {hoursLeft} hours are left to upload it before it goes back to the Hakim to decide.")
            : new("تذكير: كمّل مرفق تبرعك الناقص",
                $"عملية دفع تبرعك لسه متعلّقة. الناقص: {missingReason} "
                + $"فاضل حوالي {hoursLeft} ساعة ترفع فيها المطلوب قبل ما الطلب يرجع للحكيم يحسمه.");

    // تذكير الحكيم بعد رفع الإيصال: القرار عنده، فالتذكير ليه بس
    public static NotificationText DonationHakimReminder(
        string? language, decimal? amount, string? caseTitle) =>
        En(language)
            ? new("Donation payment awaiting your decision",
                $"A donation payment of ({amount}) EGP"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" for the case “{caseTitle}”")
                + " has its receipt uploaded and is still awaiting your confirmation.")
            : new("طلب دفع مستني قرارك",
                $"طلب دفع تبرع بـ ({amount}) جنيه"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" على حالة «{caseTitle}»")
                + " إيصاله مرفوع ولسه مستني تأكيدك.");

    public static NotificationText PledgeProofReminder(
        string? language, int quantity, string itemName, int hoursLeft) =>
        En(language)
            ? new("Reminder: upload your pledge proof",
                $"Your accepted pledge of ({quantity}) of “{itemName}” still needs its proof photo. "
                + $"About {hoursLeft} hours are left in the 48-hour window, and late proof is still accepted.")
            : new("تذكير: ارفع إثبات تعهدك",
                $"تعهدك المقبول بـ ({quantity}) من «{itemName}» لسه محتاج صورة الإثبات. "
                + $"فاضل حوالي {hoursLeft} ساعة في مهلة الـ48 ساعة، والإثبات المتأخر بيتقبل برضه.");

    public static NotificationText DonationExpired(
        string? language, decimal? amount, string? caseTitle) =>
        En(language)
            ? new("Your pledge was cancelled",
                $"Your pledge of ({amount}) EGP"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" for the case “{caseTitle}”")
                + " was cancelled because the transfer wasn't confirmed in time. If you did transfer, talk to the Wasel team.")
            : new("اتلغى تعهدك",
                $"تعهدك بـ ({amount}) جنيه"
                + (string.IsNullOrWhiteSpace(caseTitle) ? string.Empty : $" على حالة «{caseTitle}»")
                + " اتلغى لأن التحويل ماتأكدش خلال المهلة. لو حوّلت فعلاً كلّم فريق واصل.");

    // ===== طابورا المراجعة (عددي آمن لشاشة القفل) =====

    public const string HakimQueueTitle = "طابور مراجعة الحكيم";
    public const string ResearcherQueueTitle = "طلبات بحث مستنية";

    // مفاتيح فئات الطابور: اللقطة بتحمل المفتاح والعدد بس، والنص
    // بيتبني هنا بلغة المستلم.
    public const string QueueFinancialDonations = "financial_donations";
    public const string QueueInKindPledges = "in_kind_pledges";
    public const string QueueDeliveryProofs = "delivery_proofs";
    public const string QueueNewCases = "new_cases";
    public const string QueueFieldReports = "field_reports";
    public const string QueueIdentities = "identities";
    public const string QueueRegistrationRequests = "registration_requests";
    public const string QueuePasswordResetRequests = "password_reset_requests";
    public const string QueueResearchRequests = "research_requests";

    // نفس قاعدة المرحلة الأولى فوق: الاعتماد ما يوعدش بتقديم حالات
    // طول ما الإضافة للفريق بس، والوعد يرجع مع قلب العلم.
    public static NotificationText RegistrationApproved(string? language) =>
        PhaseOneCaseCreationPolicy.StaffOnly
            ? En(language)
                ? new("Your account is approved",
                    "The Hakim approved your registration. You can now pledge in-kind donations and donate from your account.")
                : new("تمت الموافقة على حسابك",
                    "الحكيم وافق على تسجيلك، وتقدر دلوقتي تتعهد بتبرعات عينية وتتبرع من حسابك.")
            : En(language)
                ? new("Your account is approved",
                    "The Hakim approved your registration. You can now submit cases and pledge in-kind donations.")
                : new("تمت الموافقة على حسابك",
                    "الحكيم وافق على تسجيلك، وتقدر دلوقتي تقدم حالات وتتعهد بتبرعات عينية.");

    public static NotificationText RegistrationRejected(
        string? language, string? rejectionReason) =>
        En(language)
            ? new("Your registration was not approved",
                string.IsNullOrWhiteSpace(rejectionReason)
                    ? "Your registration request was not approved. Please contact the Hakim."
                    : $"Your registration request was not approved. Reason: {rejectionReason}")
            : new("طلب التسجيل ما اتوافقش عليه",
                string.IsNullOrWhiteSpace(rejectionReason)
                    ? "طلب تسجيلك ما اتوافقش عليه. كلّم الحكيم عشان تعرف السبب."
                    : $"طلب تسجيلك ما اتوافقش عليه. السبب: {rejectionReason}");

    // من غير الرابط نفسه قصدًا: الرابط بيروح واتساب من الحكيم،
    // والإشعار المحفوظ ما ينفعش يبقى نسخة تانية من سر.
    public static NotificationText PasswordResetApproved(string? language) =>
        En(language)
            ? new("Password reset approved",
                "The Hakim approved your password reset request and will send you a link valid for 30 minutes to set a new password.")
            : new("تمت الموافقة على تعيين كلمة سر جديدة",
                "الحكيم وافق على طلبك وهيبعتلك رابط صالح 30 دقيقة تعيّن منه كلمة سر جديدة.");

    public static NotificationText CaseReopened(string? language, string? caseTitle) =>
        En(language)
            ? new("A case reopened for donations",
                $"The case \u201c{caseTitle}\u201d reopened after the pledge that closed it was not confirmed. If you could not donate the first time, you have another chance now.")
            : new("الحالة اتفتحت للتبرع تاني",
                $"حالة «{caseTitle}» اتفتحت تاني بعد ما التعهد اللي كان قافلها ما اتأكدش. لو ما لحقتش تتبرع المرة اللي فاتت، عندك فرصة تانية دلوقتي.");

    public static string ReviewQueueTitle(bool hakimQueue, string? language) =>
        En(language)
            ? hakimQueue ? "Hakim review queue" : "Research requests waiting"
            : hakimQueue ? HakimQueueTitle : ResearcherQueueTitle;

    /// <summary>
    /// نص طابور عددي واحد بلغة المستلم: «٥ تبرعات مالية بانتظار
    /// المراجعة». أعداد وفئات عامة بس، فآمن لشاشة القفل والمحفوظ معًا.
    /// </summary>
    public static string ReviewQueueMessage(
        IEnumerable<(string Category, int Count)> categories, string? language)
    {
        var en = En(language);
        var parts = categories
            .Where(c => c.Count > 0)
            .Select(c => $"{c.Count} {QueueCategoryLabel(c.Category, en)}")
            .ToList();

        if (parts.Count == 0)
            return en
                ? "Nothing is waiting for your review right now."
                : "مفيش حاجة مستنية مراجعتك دلوقتي.";

        return en
            ? "Waiting for your review: " + string.Join(", ", parts) + "."
            : "مستني مراجعتك: " + string.Join("، ", parts) + ".";
    }

    private static string QueueCategoryLabel(string category, bool en) =>
        category switch
        {
            QueueFinancialDonations => en
                ? "financial donations awaiting review"
                : "تبرعات مالية بانتظار المراجعة",
            QueueInKindPledges => en
                ? "in-kind pledges awaiting review"
                : "تعهدات عينية بانتظار المراجعة",
            QueueDeliveryProofs => en
                ? "delivery proofs awaiting confirmation"
                : "إثباتات تسليم بانتظار التأكيد",
            QueueNewCases => en
                ? "new cases awaiting review"
                : "حالات جديدة بانتظار المراجعة",
            QueueFieldReports => en
                ? "field reports awaiting a decision"
                : "تقارير ميدانية بانتظار القرار",
            QueueIdentities => en
                ? "identities awaiting review"
                : "هويات بانتظار المراجعة",
            QueueRegistrationRequests => en
                ? "registration requests awaiting approval"
                : "طلبات تسجيل بانتظار الموافقة",
            QueuePasswordResetRequests => en
                ? "password reset requests awaiting approval"
                : "طلبات تعيين كلمة سر بانتظار الموافقة",
            QueueResearchRequests => en
                ? "research requests awaiting a researcher"
                : "طلبات بحث بانتظار الباحث",
            // فئة مش معروفة: اسمها المفتاحي ما يطلعش للمستخدم.
            _ => en ? "items awaiting review" : "حاجات بانتظار المراجعة",
        };
}
