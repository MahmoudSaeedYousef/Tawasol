using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Services;

// مكان واحد لإضافة النقاط: بيعدّل رصيد المستخدم وبيسجل الحركة في سجل النقاط،
// من غير ما يحفظ — الحفظ بيتم مع حفظ العملية نفسها (تسليم أو اعتماد تبرع).
public class PointsService(
    IUserRepository userRepository,
    IPointsTransactionRepository pointsTransactionRepository) : IPointsService
{
    public async Task<bool> AwardAsync(
        Guid userId,
        int points,
        PointsTransactionReason reason,
        PointsReferenceType? referenceType = null,
        Guid? referenceId = null,
        CancellationToken ct = default)
    {
        if (points <= 0) return false;

        // قفل صف المستخدم قبل تعديل الرصيد: منحتان متزامنتان لنفس
        // المستخدم (اعتماد تبرع وتسليم مثلاً) بيتنفذوا واحدة ورا التانية،
        // فالرصيد بيزيد بمجموع الاتنين والدفتر بيطابق الرصيد.
        // الخدمة بتشتغل جوه transaction المستدعي دايماً.
        var user = await userRepository.GetByIdForUpdateAsync(userId, ct);
        if (user == null) return false;

        user.AddPoints(points);
        await userRepository.UpdateAsync(user);

        await pointsTransactionRepository.AddAsync(
            new PointsTransaction(userId, points, reason, referenceType, referenceId), ct);

        return true;
    }
}
