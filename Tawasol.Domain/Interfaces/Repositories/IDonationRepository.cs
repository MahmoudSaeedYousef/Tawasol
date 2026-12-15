using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IDonationRepository
{
    Task AddAsync(Donation donation, CancellationToken ct = default);
    Task<Donation?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default);
    Task<Donation> GetByIdAsync(Guid donationId, CancellationToken ct);

    // قراءة التبرع بقفل صف (UPDLOCK, ROWLOCK) جوه ترانزاكشن مفتوحة: اعتمادين
    // متزامنين لنفس التبرع بيتنفذوا واحد ورا التاني، والتاني بيلاقي الحالة
    // اتغيرت فبيرجع خطأ بدل ما يعتمد نفس التبرع مرتين.
    Task<Donation?> GetByIdForUpdateAsync(Guid donationId, CancellationToken ct = default);
    Task<List<Donation>> GetByDonorIdAsync(Guid donationId, CancellationToken ct);

    // كل التبرعات اللي حالتها كذا (بيتستخدم في طابور مراجعة الحكيم)
    Task<List<Donation>> GetByStatusAsync(DonationStatus status, CancellationToken ct = default);

    // كل التبرعات المالية بأي حالة، الأحدث الأول (صفحة تبرعات الحكيم:
    // القائمة الشاملة والبحث والفلترة والملخص بيتحسبوا منها)
    Task<List<Donation>> GetAllFinancialAsync(CancellationToken ct = default);

    // مجموع المبالغ المتعهد بيها على حالة (التبرعات المالية المعلقة). بيتقرأ من
    // الداتابيز نفسها عشان بوابة التعهد ما تتأثرش بعمود قديم.
    Task<decimal> SumPendingByCaseAsync(Guid caseId, CancellationToken ct = default);

    // هل الكود المرجعي مستخدم في تبرع ضيف قبل كده؟ (العمود فريد، ودي فحص مبكر)
    Task<bool> ReferenceCodeExistsAsync(string referenceCode, CancellationToken ct = default);

    // البحث بالكود المرجعي (شاشة «تابع تبرعك»): بيرجّع التبرع ومعاه عنوان الحالة
    // لو التبرع على حالة. null = مفيش تبرع بالكود ده.
    Task<Tawasol.Domain.ValueObjects.GuestDonationRow?> GetByReferenceCodeAsync(
        string referenceCode, CancellationToken ct = default);

    // نفس البحث بالكود، بس بنسخة متتبعة: مسار رفع الإيصال بالكود بيعدّل
    // التبرع ويحفظ، فمحتاج النسخة اللي الـDbContext بيتابعها.
    Task<Donation?> GetTrackedByReferenceCodeAsync(string referenceCode, CancellationToken ct = default);

    // نفس البحث بالكود بس بقفل صف: حسم الفائض بالكود (تحويل/طلب
    // استرداد) ما يتنفذش مرتين من طلبين متزامنين.
    Task<Donation?> GetByReferenceCodeForUpdateAsync(string referenceCode, CancellationToken ct = default);

    // تبرعات الضيف على الجهاز ده (شاشة «أثري»): بصمة الجهاز، أو بصمة العنوان+الجهاز
    // للتبرعات القديمة. مرتبة الأحدث الأول وبحد أقصى.
    Task<List<Tawasol.Domain.ValueObjects.GuestDonationRow>> GetGuestHistoryAsync(
        string? deviceHash, string? fingerprint, int take, CancellationToken ct = default);

    // عدد تبرعات الضيف من نفس البصمة بعد وقت معين (السقف اليومي)
    Task<int> CountGuestDonationsAsync(string fingerprint, DateTime sinceUtc, CancellationToken ct = default);

    // وقت إنشاء سجل تبرع ضيف من نفس البصمة جوه النافذة، مرتب من
    // الأقدم، بعد تخطي skip سجل. السقف اليومي بيستخدمه عشان يحسب
    // Retry-After الحقيقي: الانتظار لحد ما أقدم سجل محسوب يخرج من
    // نافذة الـ٢٤ ساعة. null لو مفيش سجل في المكان ده.
    Task<DateTime?> GetGuestDonationCreatedAtAsync(
        string fingerprint, DateTime sinceUtc, int skip, CancellationToken ct = default);

    // عدد التعهدات المالية اللي لسه مستنية تأكيد الحكيم على حالة معينة.
    // بيتستخدم لمنع إقفال الحالة وفي طابور المراجعة.
    Task<int> CountPendingByCaseAsync(Guid caseId, CancellationToken ct = default);

    // حذف نهائي لتبرع مالي (بيتستخدم عند حذف الحالة مع تبرعاتها)
    void Delete(Donation donation);

}