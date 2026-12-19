using Tawasol.Domain.Entities;

namespace Tawasol.Domain.Interfaces.Repositories;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);

    // قراءة بقفل صف المستخدم جوه transaction، لأي تعديل رصيد (نقاط أو
    // عدادات): تعديلان متزامنان لنفس المستخدم بيتنفذوا واحد ورا التاني
    // فمفيش تحديث بيضيع. اللي بيقفل أكتر من مستخدم يقفلهم بترتيب Id ثابت.
    Task<User?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default);
    Task<List<User>> GetAllAsync(CancellationToken ct = default);
    Task<User?> GetByPhoneAsync(string phone, CancellationToken ct = default);

    // كل المستخدمين في حالة هوية معينة: طابور مراجعة الحكيم بيدور على Pending
    Task<List<User>> GetByStatusAsync(Tawasol.Domain.Enums.UserIdentityStatus status, CancellationToken ct = default);

    // كل المستخدمين في حالة موافقة تسجيل معينة: طابور طلبات التسجيل عند الحكيم
    Task<List<User>> GetByRegistrationStatusAsync(
        Tawasol.Domain.Enums.UserRegistrationStatus status, CancellationToken ct = default);

    // عدد المستخدمين في دور معين: حماية «آخر حكيم» قبل أي حذف
    Task<int> CountInRoleAsync(string role, CancellationToken ct = default);

    // كل المستخدمين في دور معين: مستقبلو إشعارات طابور المراجعة المجمّعة
    Task<List<User>> GetByRoleAsync(string role, CancellationToken ct = default);
    Task<List<User>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);

    // تنظيف توكن جهاز ميت (FCM قال Unregistered) من كل حساب
    // مسجل عليه: نفس التوكن ممكن يقعد على أكتر من حساب لو
    // الجهاز اتبدل عليه الحساب، وسيبه بيخلي كل push جاي يفشل.
    Task<int> ClearDeviceTokenFromAllUsersAsync(
        string deviceToken, CancellationToken ct = default);
    Task<IList<string>> GetRolesAsync(Guid userId, CancellationToken ct = default);
    Task UpdateAsync(User user); // 🚀 تحويلها لـ Task Async آمن
}
