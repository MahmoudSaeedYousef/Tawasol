using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Entities;

public class CaseAttachment
{
    public Guid Id { get; private set; }
    public Guid CaseId { get; private set; }
    public string FileName { get; private set; }
    public string FilePath { get; private set; }
    public string FileType { get; private set; }
    public DateTime UploadDate { get; private set; }

    // تصنيف المرفق: صورة عرض عامة أو مستند إثبات حساس (قرار 2026-12-16).
    // المرفقات القديمة اتصنفت في الـmigration: مرفقات الطبية والغارمات
    // مستندات إثبات (هي الإلزامية هناك)، وباقي الأنواع صور عرض.
    public CaseAttachmentKind Kind { get; private set; }

    public bool IsEvidence => Kind == CaseAttachmentKind.Evidence;
    public bool IsDisplay => Kind == CaseAttachmentKind.Display;

    internal void SetKind(CaseAttachmentKind kind)
    {
        Kind = kind;

        // المستند ما يبقاش غلاف: لو كان مختاراً افتراضياً قبل إعادة
        // تصنيفه، الاختيار بيتلغي فوراً.
        if (IsEvidence)
            IsDefault = false;
    }

    // الصورة الأصلية قبل الطمس. بتتحفظ مرة واحدة (أول أصل)، ومسارها مبيطلعش
    // في أي DTO ولا أي حدث: الحكيم بس هو اللي بيقراها من endpoint مخصص.
    public string? OriginalFilePath { get; private set; }
    public string? OriginalFileName { get; private set; }
    public string? OriginalFileType { get; private set; }

    public bool HasOriginal => !string.IsNullOrEmpty(OriginalFilePath);

    // ترتيب الصورة جوه صور الحالة (0 = الأول). الحكيم هو اللي بيرتبها.
    public int SortOrder { get; private set; }

    // الصورة الافتراضية اللي بتظهر للحالة من برا (الكروت والقوايم). صورة واحدة بس.
    public bool IsDefault { get; private set; }

    public bool IsImage => !string.IsNullOrEmpty(FileType)
        && FileType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

    internal void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    internal void SetDefault(bool isDefault) => IsDefault = isDefault;

    private CaseAttachment() { }

    // بيحفظ الملف القديم كأصل لو لسه مفيش أصل محفوظ، وبيرجع true لو اتحفظ.
    // لو فيه أصل محفوظ قبل كده بيرجع false، وساعتها القديم نسخة مطموسة قديمة
    // ولازم تتمسح من التخزين.
    public bool KeepAsOriginal(string fileName, string filePath, string fileType)
    {
        if (HasOriginal) return false;

        OriginalFileName = fileName;
        OriginalFilePath = filePath;
        OriginalFileType = fileType;
        return true;
    }

    // استبدال الملف اللي المرفق بيشاور عليه (نسخة مطموسة مثلاً).
    public void ReplaceFile(string fileName, string filePath, string fileType)
    {
        FileName = fileName;
        FilePath = filePath;
        FileType = fileType;
        UploadDate = DateTime.UtcNow;
    }

    public CaseAttachment(Guid caseId, string fileName, string filePath, string fileType,
        CaseAttachmentKind kind = CaseAttachmentKind.Display)
    {
        // We leave Id as default (Guid.Empty) so EF Core knows it's an INSERT
        CaseId = caseId;
        FileName = fileName;
        FilePath = filePath;
        FileType = fileType;
        Kind = kind;
        UploadDate = DateTime.UtcNow;
    }
}
