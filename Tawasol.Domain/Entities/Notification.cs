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
    public DateTime? ExpiresAtUtc { get; private set; }
    public string? DecisionReason { get; private set; }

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
        string decisionReason)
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
