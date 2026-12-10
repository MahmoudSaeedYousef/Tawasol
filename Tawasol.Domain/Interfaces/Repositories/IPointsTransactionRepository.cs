using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IPointsTransactionRepository
{
    Task AddAsync(PointsTransaction transaction, CancellationToken ct = default);

    // سجل النقاط لمستخدم، الأحدث الأول
    Task<IEnumerable<PointsTransaction>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
}
