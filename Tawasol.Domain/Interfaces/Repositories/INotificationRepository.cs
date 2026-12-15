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

    // سياق قرار المحرك لمستلم واحد: اللي لسه مستني ميعاده واللي
    // اتبعت أو اتولد من قريب، عشان المنافسة والتجميع ومنع التكرار
    // عبر الصفات يتحسبوا من الواقع مش من ذاكرة العملية.
    Task<List<Notification>> GetDecisionContextAsync(
        Guid userId, DateTime sinceUtc, CancellationToken ct = default);

    // عدد الـpush الخارجي اللي اتبعت فعلًا في الفترة: الصامت
    // (محفوظ وبادج وملخصات متغطية) برا الحساب تمامًا.
    Task<int> CountExternalPushSentAsync(
        Guid userId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);

    // المستحق عند الموزّع: الأهم الأول.
    Task<List<Notification>> GetDueScheduledAsync(
        DateTime nowUtc, int take, CancellationToken ct = default);

    // سجل التسليم: كل محاولة إرسال من عامل الـoutbox لها صف
    // بالنتيجة والسبب، للقياس والتشخيص.
    Task AddDeliveryAttemptAsync(
        NotificationDeliveryAttempt attempt, CancellationToken ct = default);
    Task<List<NotificationDeliveryAttempt>> GetDeliveryAttemptsAsync(
        Guid notificationId, CancellationToken ct = default);
}
