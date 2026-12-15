using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class WalletRepository(AppDbContext context) : BaseRepository<Wallet>(context), IWalletRepository
{
    public async Task<Wallet?> GetByCategoryAsync(WalletCategory category, CancellationToken ct = default)
    {
        return await Context.Set<Wallet>().FirstOrDefaultAsync(w => w.Category == category, ct);
    }

    public async Task<Wallet?> GetByCategoryForUpdateAsync(WalletCategory category, CancellationToken ct = default)
    {
        // HOLDLOCK مع UPDLOCK: بيقفل مدى الفئة الفريد نفسه، فلو الخزنة لسه
        // مش موجودة إنشاء متزامن تاني بيستنى بدل ما يصطدم بالفهرس الفريد.
        // الفئة متخزنة نص (HasConversion<string>) فالمقارنة بالنص.
        var categoryName = category.ToString();
        return await Context.Set<Wallet>()
            .FromSqlInterpolated(
                $"SELECT * FROM [Wallets] WITH (UPDLOCK, ROWLOCK, HOLDLOCK) WHERE [Category] = {categoryName}")
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IEnumerable<Wallet>> GetAllAsync(CancellationToken ct = default)
    {
        return await Context.Set<Wallet>().ToListAsync(ct);
    }
}
