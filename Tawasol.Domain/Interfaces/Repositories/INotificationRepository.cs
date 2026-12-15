using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface INotificationRepository
{
    // محتاجينه في تعليم إشعار واحد كمقروء
    Task<Notification?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IEnumerable<Notification>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task AddAsync(Notification notification, CancellationToken ct = default);

    // أحدث إشعار غير مقروء بعنوان ثابت: صف طابور المراجعة المجمّع اللي
    // نصه العددي بيتحدّث مكانه بدل صف جديد لكل حدث.
    Task<Notification?> GetLatestUnreadByTitleAsync(Guid userId, string title, CancellationToken ct = default);
}
