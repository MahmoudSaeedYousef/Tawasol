namespace Tawasol.Application.Interfaces.Services;

// نتيجة محاولة حذف الملفات من التخزين
public record FileCleanupResult(int Deleted, int Failed);

public interface IFileCleanupService
{
    // بيمسح الملفات اللي مستنية في طابور الحذف، وبيشيل صفوفها بعد ما تتمسح فعلاً.
    // آمن يتنفّذ أكتر من مرة (الملف اللي مش موجود بيتعامل كأنه اتمسح).
    // caseId بيقصر الدفعة على ملفات حالة معيّنة.
    Task<FileCleanupResult> ProcessPendingAsync(int batchSize = 200, Guid? caseId = null, CancellationToken ct = default);
}
