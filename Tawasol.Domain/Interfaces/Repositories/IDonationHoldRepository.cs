using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IDonationHoldRepository
{
    Task AddAsync(DonationHold hold, CancellationToken ct = default);

    // قراءة متتبعة: مسارات التعديل/الإلغاء/التحويل بتعدّل وبتحفظ
    Task<DonationHold?> GetByIdAsync(Guid holdId, CancellationToken ct = default);

    Task<DonationHold?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default);

    // كل حجوزات الحالة اللي لسه Active في الداتابيز (منها اللي مهلتها
    // عدّت ولسه ما اتعلّمتش Expired): اللي بينادي بيفرّق الحي من المنتهي
    // وبيعلّم المنتهي، وده بيحصل تحت قفل صف الحالة فمفيش سباق.
    Task<List<DonationHold>> ListActiveByCaseAsync(Guid caseId, CancellationToken ct = default);

    // حالات عندها حجوزات نشطة مهلتها عدّت، للجوب الخلفي اللي بيحررها
    // ويبث الحضور الجديد. حد أقصى لعدد الحالات في الجولة الواحدة.
    Task<List<Guid>> ListCaseIdsWithExpiredActiveHoldsAsync(
        DateTime nowUtc, int take, CancellationToken ct = default);
}
