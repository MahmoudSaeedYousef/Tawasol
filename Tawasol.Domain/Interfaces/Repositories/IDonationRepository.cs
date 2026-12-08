using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IDonationRepository
{
    Task AddAsync(Donation donation, CancellationToken ct = default);
    Task<Donation> GetByIdAsync(Guid donationId, CancellationToken ct);
    Task<List<Donation>> GetByDonorIdAsync(Guid donationId, CancellationToken ct);

    // حذف نهائي لتبرع مالي (بيتستخدم عند حذف الحالة مع تبرعاتها)
    void Delete(Donation donation);

}