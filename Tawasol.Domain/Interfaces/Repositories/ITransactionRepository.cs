using System.Linq.Expressions;
using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface ITransactionRepository
{
    Task<Transaction?> GetByIdAsync(Guid id, CancellationToken ct = default);
    // Task<IEnumerable<Transaction>> GetByCaseIdAsync(Guid caseId, CancellationToken ct = default);
    // Task<IEnumerable<Transaction>> GetByDonorIdAsync(Guid donorId, CancellationToken ct = default);
    Task AddAsync(Transaction transaction, CancellationToken ct = default);

    // كل الحركات: بيستخدمها تقرير الخزاين عشان يحسب الداخل والخارج لكل خزنة
    Task<IEnumerable<Transaction>> GetAllAsync(
        Expression<Func<Transaction, bool>>? predicate = null,
        CancellationToken ct = default);
}
