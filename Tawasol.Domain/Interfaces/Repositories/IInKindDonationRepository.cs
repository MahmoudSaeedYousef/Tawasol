using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories; // أو الـ Namespace بتاعك في الـ Application

public interface IInKindDonationRepository
{
    Task<InKindDonation?> GetByIdAsync(Guid id, CancellationToken ct = default);

    // قراءة التعهد بقفل صف (UPDLOCK, ROWLOCK) جوه ترانزاكشن مفتوحة، بعد قفل
    // البند: قراران متزامنان على نفس التعهد (قبول/رفض/إلغاء/انتهاء) بيتنفذوا
    // واحد ورا التاني، والتاني بيشوف الحالة الجديدة وبيترفض.
    Task<InKindDonation?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default);
    Task<IEnumerable<InKindDonation>> GetByDonorIdAsync(Guid donorId, CancellationToken ct = default);
    Task<IEnumerable<InKindDonation>> GetByCaseItemIdAsync(Guid caseItemId, CancellationToken ct = default);
    Task<IEnumerable<InKindDonation>> GetAllAsync(System.Linq.Expressions.Expression<Func<InKindDonation, bool>>? predicate = null, CancellationToken ct = default);
    Task AddAsync(InKindDonation donation, CancellationToken ct = default);
    Task<InKindDonation?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default);
    Task Update(InKindDonation donation, CancellationToken ct = default);
    Task<IEnumerable<InKindDonation>> GetByDonorIdWithCasesAsync(Guid donorId, CancellationToken ct);

    // الكود المرجعي للتعهد العيني: فحص فرادة استباقي قبل الحفظ (الفهرس الفريد
    // في الداتابيز هو الحكم النهائي)، والبحث بالكود لشاشة «تابع تبرعك».
    Task<bool> ReferenceCodeExistsAsync(string referenceCode, CancellationToken ct = default);

    Task<Tawasol.Domain.ValueObjects.InKindDonationRow?> GetByReferenceCodeAsync(
        string referenceCode, CancellationToken ct = default);

    // حذف نهائي لمجموعة تعهدات عينية (بيتستخدم عند حذف الحالة مع بنودها)
    void DeleteRange(IEnumerable<InKindDonation> donations);

    // هل عند المتبرع تعهد عيني لسه مستني مراجعة على أي بند من بنود الحالة دي؟
    // بيتستخدم لمنع التكرار: طلب معلق واحد لكل حالة.
}