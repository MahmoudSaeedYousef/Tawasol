using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Admin.Commands.SetUserActive;

// تعطيل أو تفعيل حساب. التعطيل بيقفل الدخول وبيحفظ البيانات، مفيش حذف.
public record SetUserActiveCommand(
    Guid UserId,
    bool IsActive,
    Guid ActorId) : IRequest<Result<bool>>;
