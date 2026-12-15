using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IHomeBannerStateRepository
{
    // كل حالات بانر الحساب، شاملة شواهد القبر والتأجيلات المنتهية:
    // الدمج محتاجهم عشان فعل قديم من جهاز تاني ما يرجّعش حدث.
    Task<List<HomeBannerState>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task AddAsync(HomeBannerState state, CancellationToken ct = default);
    void Remove(HomeBannerState state);
}
