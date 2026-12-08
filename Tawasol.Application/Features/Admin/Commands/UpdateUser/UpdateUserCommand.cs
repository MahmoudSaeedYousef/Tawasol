using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Admin.Commands.UpdateUser;

// تعديل بيانات مستخدم من صفحة الإدارة: الاسم والموبايل والدور.
public record UpdateUserCommand(
    Guid UserId,
    string FullName,
    string PhoneNumber,
    string? Role,
    Guid ActorId) : IRequest<Result<bool>>;
