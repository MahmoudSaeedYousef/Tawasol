using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Auth.Commands.Logout;

public record LogoutCommand(Guid UserId, string RefreshToken, string? DeviceToken = null) : IRequest<Result<bool>>;
