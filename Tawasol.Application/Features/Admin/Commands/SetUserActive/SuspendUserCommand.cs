using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Admin.Commands.SetUserActive;

// تعطيل حساب بسب اختياري. السبب بيتحفظ مع وقت التعطيل وبيظهر في قايمة المستخدمين،
// وبيتشال أول ما الحكيم يرجّع الحساب شغال.
// منفصل عن SetUserActiveCommand عشان طلبات التعطيل القديمة (من غير سبب) تفضل شغالة.
public record SuspendUserCommand(
    Guid UserId,
    string? Reason,
    Guid ActorId) : IRequest<Result<bool>>;
