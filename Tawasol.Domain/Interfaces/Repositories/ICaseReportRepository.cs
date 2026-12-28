using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Interfaces.Repositories;

// بلاغات «بلّغ عن حالة»: الحفظ والعدّ للحدود، وقايمة الحكيم بس.
// مفيش أي قراءة عامة هنا: البلاغات بيانات حساسة للحكيم وحده.
public interface ICaseReportRepository
{
    Task AddAsync(CaseReport report, CancellationToken ct = default);

    // بلاغ متتبَّع لتغيير الحالة عند الحكيم (null = مش موجود)
    Task<CaseReport?> GetByIdAsync(Guid id, CancellationToken ct = default);

    // عدّ بلاغات نفس رقم التواصل من وقت معين (حد 3 في 30 يوم)
    Task<int> CountByContactPhoneSinceAsync(
        string contactPhone, DateTime sinceUtc, CancellationToken ct = default);

    // عدّ بلاغات نفس هاش عنوان الشبكة من وقت معين (حد 5 في اليوم)
    Task<int> CountByIpHashSinceAsync(
        string ipHash, DateTime sinceUtc, CancellationToken ct = default);

    // قايمة الحكيم: الأحدث أولاً، وفلترة اختيارية بالحالة، وكل سطر
    // معاه تنبيه تكرار محتمل لو الرقم ظهر في بلاغ أقدم
    Task<IReadOnlyList<CaseReportRow>> ListForHakimAsync(
        CaseReportStatus? status, CancellationToken ct = default);

    // نفس رقم التواصل ظهر في بلاغ أقدم من الوقت ده؟ (تنبيه التكرار)
    Task<bool> HasOlderReportWithPhoneAsync(
        string contactPhone, DateTime beforeUtc, CancellationToken ct = default);

    // عدّاد البلاغات الجديدة جوه التطبيق (مفيش إشعار فوري)
    Task<int> CountNewAsync(CancellationToken ct = default);
}
