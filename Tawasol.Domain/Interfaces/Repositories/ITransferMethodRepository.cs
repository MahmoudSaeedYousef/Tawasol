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

    // سجل التغييرات: بيتضاف في نفس الحفظ بتاع التغيير نفسه (نفس الـcontext)،
    // فمفيش تغيير يعدي من غير سجل ولا سجل من غير تغيير.
    Task AddChangeLogAsync(TransferMethodChangeLog log, CancellationToken ct = default);

    // أحدث تغييرات الأول، للحكيم.
    Task<IReadOnlyList<TransferMethodChangeLog>> GetChangeLogsAsync(
        int take, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}
