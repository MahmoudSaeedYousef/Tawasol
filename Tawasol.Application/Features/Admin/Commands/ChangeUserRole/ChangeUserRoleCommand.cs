using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Admin.Commands.ChangeUserRole;

public record ChangeUserRoleCommand(Guid UserId, string Role, Guid ActorId) : IRequest<Result<bool>>;
