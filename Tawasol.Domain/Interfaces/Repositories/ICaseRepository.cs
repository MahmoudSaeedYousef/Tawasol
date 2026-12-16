using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface ICaseRepository
{
    Task<Case?> GetByIdAsync(Guid id, CancellationToken ct = default);

    // قراءة الحالة بقفل صف (UPDLOCK, ROWLOCK) جوه ترانزاكشن مفتوحة: تعهدين
    // متزامنين على نفس الحالة بيتنفذوا واحد ورا التاني، فالمتعهد بيه مايتعداش الهدف.
    Task<Case?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default);
    Task<Case?> GetByIdWithReportsAsync(Guid id, CancellationToken ct = default);

    // قراءة خفيفة لصفحة المشاركة العامة: الحالة ومرفقاتها بس (من غير تبرعات
    // ولا تقارير)، عشان الصفحة والصورة يردّوا بسرعة من غير تحميل كيانات مش مستخدمة.
    Task<Case?> GetWithAttachmentsAsync(Guid id, CancellationToken ct = default);
    Task<(IEnumerable<Case> Cases, int TotalCount)> GetCasesPagedAsync(List<CaseStatus> statuses,
        string? searchTerm,
        string? categoryFilter,
        bool? requestIsUrgent,
        int pageNumber,
        int pageSize,
        Guid? ownerId = null,
        Guid? viewerId = null,
        string? viewerRole = null,
        string? sortBy = null,
        // فلتر المكان: بيطبّق بس لو القيمة موجودة، والفاضي بيتجاهل
        string? governorate = null,
        string? village = null,
        CancellationToken ct = default);
    Task<IEnumerable<Case>> GetCasesByStatusAsync(CaseStatus status, CancellationToken ct = default);

    // حالات لسه مستنية تأكيد هوية صاحبها: بتتفك أول ما الحكيم يوافق على الهوية
    Task<List<Case>> GetAwaitingIdentityByCreatorAsync(Guid createdBy, CancellationToken ct = default);
    Task AddAsync(Case @case, CancellationToken ct = default);

    // عدد حالات المستخدم المفتوحة (لسه ما اتحسمتش: مراجعة/بحث/منشورة)،
    // لحد الإنشاء أقصى 3 حالات مفتوحة لكل مستخدم عادي.
    Task<int> CountOpenByCreatorAsync(Guid createdBy, CancellationToken ct = default);
    Task<Case?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default);
    void Update(Case @case);
    void Delete(Case @case);

    // حذف الحالة وكل ما يتعلق بها (تبرعات، تعهدات عينية، بنود، مرفقات، تقارير،
    // أحداث، إشعارات) وبيرجّع مسارات الملفات وعدد الصفوف اللي اتشالت.
    // لازم يتنفّذ جوه ترانزاكشن، وبيرجع null لو الحالة مش موجودة.
    Task<CaseCascadeResult?> DeleteCascadeAsync(Guid caseId, CancellationToken ct = default);
    Task<(int receivedItemCount,int fulfilledCasesCount,decimal totalDonationAmount)> GetVillageStatsAsync(CancellationToken cancellationToken);

    // حالة مفتوحة مقترحة للي كان واقف في طابور حالة اكتملت.
    Task<Case?> GetSuggestedOpenCaseAsync(Guid excludeCaseId, CancellationToken ct = default) =>
        Task.FromResult<Case?>(null);
}
