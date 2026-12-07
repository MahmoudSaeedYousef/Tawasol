using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Admin.Commands.SetDeliveryLocationVerification;

public record SetDeliveryLocationVerificationCommand(bool Enabled, Guid ActorId) : IRequest<Result<bool>>;
