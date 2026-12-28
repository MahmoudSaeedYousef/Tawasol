using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Interfaces.Repositories;

// رسائل «شكوى أو اقتراح»: إرسال عام بحدود ضد الإزعاج، وقائمة
// للحكيم بس. مفيش أي قراءة عامة للرسائل ولا لصاحبها.
public interface IFeedbackMessageRepository
{
    Task AddAsync(FeedbackMessage message, CancellationToken ct = default);
    Task<FeedbackMessage?> GetByIdAsync(Guid id, CancellationToken ct = default);

    // قائمة الحكيم: الأحدث الأول، بفلترة اختيارية بالحالة و/أو النوع
    Task<List<FeedbackMessage>> GetForAdminAsync(
        FeedbackMessageStatus? status, FeedbackMessageType? type,
        CancellationToken ct = default);

    Task<int> CountByStatusAsync(
        FeedbackMessageStatus status, CancellationToken ct = default);

    // عدّادات حد الإزعاج: نفس هاش العنوان في نافذة، ونفس رقم
    // التواصل في نافذة أطول. Get*CreatedAtAsync بتجيب وقت الرسالة
    // اللي خروجها من النافذة بيفتح مكان (skip من الأقدم)، عشان
    // وقت الانتظار في 429 يبقى حقيقي مش تقريبي، زي سقف تبرع الضيف.
    Task<int> CountByIpHashSinceAsync(
        string ipHash, DateTime sinceUtc, CancellationToken ct = default);
    Task<DateTime?> GetIpHashCreatedAtAsync(
        string ipHash, DateTime sinceUtc, int skip, CancellationToken ct = default);
    Task<int> CountByContactPhoneSinceAsync(
        string contactPhone, DateTime sinceUtc, CancellationToken ct = default);
    Task<DateTime?> GetContactPhoneCreatedAtAsync(
        string contactPhone, DateTime sinceUtc, int skip, CancellationToken ct = default);
}
