namespace Tawasol.Domain.Interfaces.Repositories;

// عدّ طلبات استرداد كلمة السر المستنية قرار الحكيم لطابور مراجعته.
public interface IPasswordResetRequestRepository
{
    Task<int> CountPendingAsync(CancellationToken ct = default);
    Task<DateTime?> OldestPendingAtAsync(CancellationToken ct = default);
}
