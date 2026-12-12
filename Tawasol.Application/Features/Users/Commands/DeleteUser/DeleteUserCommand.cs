using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;

namespace Tawasol.Application.Features.Users.Commands.DeleteUser;

// حذف نهائي لمستخدم وكل بياناته. أداة تنضيف للتطوير، ومقفولة افتراضياً.
public record DeleteUserCommand(Guid TargetUserId, Guid ActorId)
    : IRequest<Result<DeleteUserResponseDto>>;
