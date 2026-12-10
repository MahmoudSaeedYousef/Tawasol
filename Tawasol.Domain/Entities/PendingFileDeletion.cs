using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

// ملف مستني يتشال من التخزين بعد ما صفوفه اتشالت من الداتابيز.
// الصف بيتكتب في نفس ترانزاكشن الحذف، وبيتشال بعد ما الملف يتمسح فعلاً،
// فلو المسح فشل أو السيرفر وقع الصف بيفضل ويتنفذ في المحاولة اللي بعدها.
public class PendingFileDeletion
{
    public Guid Id { get; private set; }
    public string FilePath { get; private set; } = string.Empty;
    public Guid? CaseId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    private PendingFileDeletion()
    {
    }

    public PendingFileDeletion(string filePath, Guid? caseId = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new DomainException("File path is required.");

        Id = Guid.NewGuid();
        FilePath = filePath;
        CaseId = caseId;
        CreatedAt = DateTime.UtcNow;
    }

    // كل محاولة فاشلة بتتسجل، عشان نعرف الملف اللي بيفشل دايمًا
    public void MarkAttempt(string? error)
    {
        Attempts++;
        LastError = error;
    }
}
