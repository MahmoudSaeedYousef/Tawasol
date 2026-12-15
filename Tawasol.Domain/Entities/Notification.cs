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
}
