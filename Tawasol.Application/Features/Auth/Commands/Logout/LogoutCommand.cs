using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Auth.Commands.Logout;

public record LogoutCommand(Guid UserId, string RefreshToken) : IRequest<Result<bool>>;
