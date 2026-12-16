namespace Tawasol.Application.Interfaces.Services;

// تنضيف دوري لصفوف رموز التجديد اللي انتهى سقفها المطلق من مدة.
// بقاء الصفوف المبطلة قبل كده شرط لكشف إعادة الاستخدام، فالحذف
// بيتأخر 30 يوم بعد السقف المطلق وما بيلمسش أي صف لسه سارٍ.
public interface IRefreshTokenMaintenanceService
{
    Task<int> DeleteExhaustedTokensAsync(CancellationToken ct = default);
}
