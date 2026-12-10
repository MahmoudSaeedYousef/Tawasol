using Tawasol.Domain.Enums;

namespace Tawasol.Application.Interfaces.Services;

public interface IPointsService
{
    /// <summary>
    /// بيضيف النقاط لرصيد المستخدم وبيسجل حركة في سجل النقاط.
    /// مفيش SaveChanges هنا: الحفظ بيتم مع الترانزاكشن بتاعة العملية اللي طلبت النقاط.
    /// بيرجع false لو المستخدم مش موجود أو النقاط أقل من واحد.
    /// </summary>
    Task<bool> AwardAsync(
        Guid userId,
        int points,
        PointsTransactionReason reason,
        PointsReferenceType? referenceType = null,
        Guid? referenceId = null,
        CancellationToken ct = default);
}
