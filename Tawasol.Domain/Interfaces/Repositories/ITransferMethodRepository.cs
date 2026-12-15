using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

// طرق التحويل: القراءة العامة بترجّع المفعّل بس، ولوحة الإدارة بترجّع الكل
// عشان تقدر تشغّل وتوقف وتعدّل الترتيب.
public interface ITransferMethodRepository
{
    Task<IReadOnlyList<TransferMethod>> GetAllAsync(CancellationToken ct = default);

    Task<IReadOnlyList<TransferMethod>> GetEnabledAsync(CancellationToken ct = default);

    Task<TransferMethod?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task AddAsync(TransferMethod method, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
