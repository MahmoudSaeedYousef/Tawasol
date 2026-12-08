namespace Tawasol.Application.Interfaces.Services;

/// <summary>
/// تنضيف جدول سجل الأخطاء: بالعمر وبالحد الأقصى لعدد الصفوف.
/// </summary>
public interface ILogMaintenanceService
{
    // بيمسح الصفوف الأقدم من RetentionDays على دفعات
    Task<int> DeleteOlderThanAsync(CancellationToken cancellationToken);

    // بيمسح الأقدم لحد ما الصفوف ترجع لـ MaxRows على دفعات
    Task<int> TrimToMaxRowsAsync(CancellationToken cancellationToken);
}
