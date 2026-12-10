using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

// طابور الملفات اللي مستنية تتشال من التخزين بعد نجاح حذف صفوفها.
public interface IPendingFileDeletionRepository
{
    Task AddRangeAsync(IEnumerable<PendingFileDeletion> items, CancellationToken ct = default);

    // دفعة بالترتيب الزمني، ولو اتحدد حالة معيّنة تبقى ملفاتها بس
    Task<List<PendingFileDeletion>> GetBatchAsync(int batchSize, Guid? caseId = null, CancellationToken ct = default);

    void RemoveRange(IEnumerable<PendingFileDeletion> items);

    Task<int> CountAsync(CancellationToken ct = default);
}
