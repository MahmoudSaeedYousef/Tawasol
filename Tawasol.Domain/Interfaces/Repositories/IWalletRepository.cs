using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IWalletRepository
{
    Task<Wallet?> GetByCategoryAsync(WalletCategory category, CancellationToken ct = default);

    // قراءة بقفل صف الخزنة جوه transaction: اعتمادان متزامنان لنفس الخزنة
    // بيتنفذوا واحد ورا التاني، فالإيداع التاني بيقرأ الرصيد بعد الأول
    // ومفيش إيداع بيضيع من الرصيد بينما الدفتر مسجل الاتنين.
    Task<Wallet?> GetByCategoryForUpdateAsync(WalletCategory category, CancellationToken ct = default);
    Task<IEnumerable<Wallet>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(Wallet wallet, CancellationToken ct = default);
}
