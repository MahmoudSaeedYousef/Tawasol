using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IDonationQueueRepository
{
    Task AddAsync(DonationQueueEntry entry, CancellationToken ct = default);
    Task<DonationQueueEntry?> GetByIdAsync(Guid entryId, CancellationToken ct = default);
    Task<DonationQueueEntry?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default);

    // أماكن الطابور الحية مرتبة بوقت الدخول، متتبعة: اللي بينادي
    // بيطبّق الانتهاء والترقية تحت قفل صف الحالة.
    Task<List<DonationQueueEntry>> ListLiveByCaseAsync(Guid caseId, CancellationToken ct = default);

    // أحدث مكان لصاحبه على الحالة بأي حالة (حي أو منتهي أو مكتمل)،
    // قراءة بس: GET الحالة بعد انتهاء الدور لازم يقول «منتهي» مش
    // يبص على الأحياء بس ويرجّع waiting وهمية بصفر قدامه.
    Task<DonationQueueEntry?> GetLatestByOwnerAsync(Guid caseId, string ownerKey, CancellationToken ct = default);

    // حالات عندها أماكن حية، للجوب الخلفي اللي بيحرّك الطابور بنفسه
    Task<List<Guid>> ListCaseIdsWithLiveEntriesAsync(int take, CancellationToken ct = default);

    // جمهور المهتمين بالحالة من الطابور لغرض إبلاغ إعادة الفتح بس
    Task<List<Guid>> GetAudienceDonorIdsAsync(Guid caseId, CancellationToken ct = default);
}
