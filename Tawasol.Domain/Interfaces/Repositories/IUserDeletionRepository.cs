using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Interfaces.Repositories;

// حذف نهائي لمستخدم وكل ما يتعلق بيه. أداة تطوير، مش عملية يومية.
public interface IUserDeletionRepository
{
    // بيجمع كل اللي هيتمسح من غير ما يمسح حاجة (للمعاينة وللحذف نفسه).
    // بيرجع null لو المستخدم مش موجود.
    Task<UserDeletionPlan?> BuildPlanAsync(Guid userId, CancellationToken ct = default);

    // بيحذف صفوف المستخدم وكل اللي متعلق بيه، وبيعيد حساب أرقام الحالات التانية
    // اللي كان ليه تبرعات فيها. لازم يتنفّذ جوه ترانزاكشن.
    // بيرجع عدد الحالات التانية اللي اتعاد حسابها.
    Task<int> DeleteAsync(UserDeletionPlan plan, CancellationToken ct = default);
}
