using Tawasol.Domain.Entities;

namespace Tawasol.Application.Interfaces.Services;

// خدمة واحدة لإبطال الجلسات يستخدمها الكل: الخروج، التعليق، طلب
// الحذف وتنفيذه، تغيير كلمة السر، تغيير الدور. الإبطال دايماً بسبب
// مسجل، وبيعمل على عائلة الجلسة (جهاز واحد) أو على كل عائلات المستخدم
// مع استثناء العائلة الحالية عند الحاجة.
public interface ISessionRevocationService
{
    Task<int> RevokeSessionFamilyAsync(
        Guid familyId, RefreshTokenRevocationReason reason, CancellationToken ct = default);

    Task<int> RevokeAllUserSessionsAsync(
        Guid userId, RefreshTokenRevocationReason reason, Guid? exceptFamilyId = null, CancellationToken ct = default);
}
