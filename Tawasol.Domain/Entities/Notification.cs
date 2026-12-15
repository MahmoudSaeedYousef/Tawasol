using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Entities;

public class Notification
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Title { get; private set; }
    public string Message { get; private set; }
    public bool IsRead { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // الحالة اللي الإشعار اتولد بسببها (لو فيه). بيتمسح معاها في الحذف النهائي.
    public Guid? CaseId { get; private set; }

    // قرار محرك الإشعارات الذكي: النوع والأولوية وعلاقة المستلم
    // وحالة الـpush الخارجي. الإشعار المحفوظ نفسه (الصامت) موجود
    // دايمًا، والقرار بيحكم الـpush بس: يطلع دلوقتي ولا يتأجل
    // ولا يتجمع ولا ينزل محفوظ وبادج ولا يتلغي.
    public string? Type { get; private set; }
    public NotificationPriority Priority { get; private set; }
    public NotificationRecipientRelation RecipientRelation { get; private set; }
    public NotificationPushState PushState { get; private set; }
    public DateTime? PushScheduledForUtc { get; private set; }
    public DateTime? PushSentAtUtc { get; private set; }
    public string? GroupKey { get; private set; }
    public string? EventKey { get; private set; }

    // مفتاح سطح البانر لنفس الحدث (proof:<id>، returned:<id>،
    // result:<id>، confirm:<id>) لو الحدث له مرشح بانر أصلًا.
    // ده اللي الموبايل بيقمع بيه تكرار بادج الجرس مع البانر
    // والشريط: نفس المفتاح يعني نفس الحدث، وnull أو مفتاح مختلف
    // يعني حدث مختلف ما يتكتمش أبدًا. الإشعار نفسه بيفضل في
    // القائمة، القمع على عدّاد البادج بس.
    public string? SurfaceKey { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public string? DecisionReason { get; private set; }

    // الـoutbox: صف الإشعار نفسه هو صف الـoutbox. القرار وحالة
    // الإرسال ونص الـpush الخارجي (الآمن لشاشة القفل، وممكن
    // يختلف عن نص المحفوظ اللي فيه سبب الرفض) وآخر نتيجة
    // تسليم كلها على الصف، وبتتحفظ مع العملية الأصلية في نفس
    // الترانزاكشن. الإرسال الفعلي من عامل خلفي بعد الحفظ بس،
    // فمفيش push عن عملية ما اتحفظتش، وفشل الإرسال ما يبوظش
    // عملية نجحت. كل محاولة لها صف في سجل التسليم كمان.
    public string? PushTitle { get; private set; }
    public string? PushBody { get; private set; }
    public int PushAttemptCount { get; private set; }
    public DateTime? LastPushAttemptAtUtc { get; private set; }
    public string? LastPushErrorCode { get; private set; }
    public string? LastPushError { get; private set; }
    public string? PushProviderMessageId { get; private set; }

    private Notification() { }

    public Notification(Guid userId, string title, string message, Guid? caseId = null)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Title = title;
        Message = message;
        IsRead = false;
        CreatedAt = DateTime.UtcNow;
        CaseId = caseId;
        Priority = NotificationPriority.Personal;
        RecipientRelation = NotificationRecipientRelation.Guest;
        PushState = NotificationPushState.NotPlanned;
    }

    public void MarkAsRead()
    {
        IsRead = true;
    }

    // إشعار طابور المراجعة المجمّع: صف واحد غير مقروء نصه العددي بيتحدّث
    // مكانه مع كل حدث، ووقته بيتحرك عشان يفضل فوق القائمة. كده البادج
    // بيتحرك فورًا من غير صف جديد لكل تبرع أو حالة.
    public void UpdateMessage(string message)
    {
        Message = message;
        CreatedAt = DateTime.UtcNow;
    }

    // تحديث عنوان ونص صف قائم مكانه: إشعار طابور المراجعة لو لغة
    // صاحبه اتغيرت، العنوان والنص بيتبدلوا للغة الجديدة بدل صف تاني.
    public void UpdateContent(string title, string message)
    {
        Title = title;
        Message = message;
        CreatedAt = DateTime.UtcNow;
    }

    public void ApplyDecision(
        string type,
        NotificationPriority priority,
        NotificationRecipientRelation relation,
        string groupKey,
        string eventKey,
        DateTime? expiresAtUtc,
        NotificationPushState pushState,
        DateTime? pushScheduledForUtc,
        string decisionReason,
        string? pushTitle = null,
        string? pushBody = null,
        string? surfaceKey = null)
    {
        Type = type;
        Priority = priority;
        RecipientRelation = relation;
        GroupKey = groupKey;
        EventKey = eventKey;
        ExpiresAtUtc = expiresAtUtc;
        PushState = pushState;
        PushScheduledForUtc = pushScheduledForUtc;
        DecisionReason = decisionReason;
        PushTitle = pushTitle;
        PushBody = pushBody;
        SurfaceKey = surfaceKey;

        // قرار جديد = دورة تسليم جديدة (صف طابور مراجعة بيتعاد
        // استخدامه مثلًا): عدّاد المحاولات بيبدأ من الصفر،
        // والمحاولات القديمة فضلت في سجل التسليم للقياس.
        PushAttemptCount = 0;
        LastPushAttemptAtUtc = null;
        LastPushErrorCode = null;
        LastPushError = null;
        PushProviderMessageId = null;
        PushSentAtUtc = null;
    }

    // تحديث نص الـpush المستني في الـoutbox من غير قرار جديد:
    // صف طابور المراجعة العددي بيتحدّث مكانه، فاللي هيتبعت
    // لازم يكون آخر عدد مش العدد وقت الجدولة.
    public void UpdatePushText(string pushTitle, string pushBody)
    {
        PushTitle = pushTitle;
        PushBody = pushBody;
    }

    // محاولة إرسال نجحت: الحالة والوقت ومعرّف المزوّد على
    // الصف، وده بس اللي بيتحسب push خارجي في سقف الـ10.
    public void RecordPushSucceeded(DateTime attemptedAtUtc, string? providerMessageId)
    {
        PushAttemptCount++;
        LastPushAttemptAtUtc = attemptedAtUtc;
        LastPushErrorCode = null;
        LastPushError = null;
        PushProviderMessageId = Truncate(providerMessageId, 200);
        MarkPushSent(attemptedAtUtc);
    }

    // محاولة فشلت ولسه فيه إعادة: الصف يفضل مجدول لميعاد
    // الإعادة، والسبب متسجل على الصف وفي سجل المحاولات.
    public void RecordPushFailedWillRetry(
        DateTime attemptedAtUtc, string? errorCode, string? error, DateTime nextRetryAtUtc)
    {
        PushAttemptCount++;
        LastPushAttemptAtUtc = attemptedAtUtc;
        LastPushErrorCode = Truncate(errorCode, 64);
        LastPushError = Truncate(error, 500);
        PushState = NotificationPushState.Scheduled;
        PushScheduledForUtc = nextRetryAtUtc;
        DecisionReason = "delivery_retry";
    }

    // فشل نهائي: استنفدنا الإعادة أو الخطأ ما بيقبلش إعادة
    // (توكن ميت). المحفوظ والبادج زي ما هم، والـpush بيقف
    // هنا بدل ما يفضل يتحاول للأبد.
    public void RecordPushFailedFinal(
        DateTime attemptedAtUtc, string? errorCode, string? error)
    {
        PushAttemptCount++;
        LastPushAttemptAtUtc = attemptedAtUtc;
        LastPushErrorCode = Truncate(errorCode, 64);
        LastPushError = Truncate(error, 500);
        PushState = NotificationPushState.Failed;
        PushScheduledForUtc = null;
        DecisionReason = "delivery_failed";
    }

    // إشعار اتغطى بملخص وفشل الملخص نهائيًا: بياخد نفس حالة
    // الفشل من غير محاولة لوحده، فمفيش صف بيضيع في النص.
    public void MarkPushFailed(string decisionReason)
    {
        PushState = NotificationPushState.Failed;
        PushScheduledForUtc = null;
        DecisionReason = decisionReason;
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null
        : value.Length <= max ? value : value[..max];

    // هوية الإشعار لمسارات ما بتعديش على محرك القرار (طابور
    // المراجعة المجمّع): نوع ومفتاح حدث ثابت، عشان الموبايل
    // يميّز نفس الحدث من حدث تاني شبهه.
    public void SetIdentity(string type, string eventKey, string? surfaceKey = null)
    {
        Type = type;
        EventKey = eventKey;
        SurfaceKey = surfaceKey;
    }

    public void MarkPushSent(DateTime sentAtUtc)
    {
        PushState = NotificationPushState.Sent;
        PushSentAtUtc = sentAtUtc;
        PushScheduledForUtc = null;
    }

    public void ReschedulePush(DateTime scheduledForUtc, string decisionReason)
    {
        PushState = NotificationPushState.Scheduled;
        PushScheduledForUtc = scheduledForUtc;
        DecisionReason = decisionReason;
    }

    public void MarkPushSuppressed(string decisionReason)
    {
        PushState = NotificationPushState.Suppressed;
        PushScheduledForUtc = null;
        DecisionReason = decisionReason;
    }

    public void MarkPushCancelled(string decisionReason)
    {
        PushState = NotificationPushState.Cancelled;
        PushScheduledForUtc = null;
        DecisionReason = decisionReason;
    }

    // اتغطى بملخص مجمع: مش push لوحده فمش بيتحسب في السقف.
    public void MarkGroupedIntoSummary()
    {
        PushState = NotificationPushState.GroupedIntoSummary;
        PushScheduledForUtc = null;
    }

    // نفس الحدث وصل بصفة أعلى أولوية: النسخة الصامتة دي تتشال
    // من البادج عشان الحدث يوصل مرة واحدة بس.
    public void Supersede(string decisionReason)
    {
        IsRead = true;
        MarkPushCancelled(decisionReason);
    }
}
