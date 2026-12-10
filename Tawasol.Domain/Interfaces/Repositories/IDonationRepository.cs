using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IDonationRepository
{
    Task AddAsync(Donation donation, CancellationToken ct = default);
    Task<Donation> GetByIdAsync(Guid donationId, CancellationToken ct);

    // قراءة التبرع بقفل صف (UPDLOCK, ROWLOCK) جوه ترانزاكشن مفتوحة: اعتمادين
    // متزامنين لنفس التبرع بيتنفذوا واحد ورا التاني، والتاني بيلاقي الحالة
    // اتغيرت فبيرجع خطأ بدل ما يعتمد نفس التبرع مرتين.
    Task<Donation?> GetByIdForUpdateAsync(Guid donationId, CancellationToken ct = default);
    Task<List<Donation>> GetByDonorIdAsync(Guid donationId, CancellationToken ct);

    // كل التبرعات اللي حالتها كذا (بيتستخدم في طابور مراجعة الحكيم)
    Task<List<Donation>> GetByStatusAsync(DonationStatus status, CancellationToken ct = default);

    // حذف نهائي لتبرع مالي (بيتستخدم عند حذف الحالة مع تبرعاتها)
    void Delete(Donation donation);

    // هل عند المتبرع تبرع مالي لسه مستني مراجعة على الحالة دي؟
    // بيتستخدم لمنع التكرار: طلب معلق واحد لكل حالة.
    Task<bool> HasPendingDonationOnCaseAsync(Guid donorId, Guid caseId, CancellationToken ct = default);

}