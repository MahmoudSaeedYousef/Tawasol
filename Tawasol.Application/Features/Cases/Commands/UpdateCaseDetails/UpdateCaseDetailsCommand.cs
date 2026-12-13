using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.UpdateCaseDetails;

public record UpdateCaseDetailsCommand(
    Guid CaseId,
    string? Title,
    string? Description,
    Guid ActorId) : IRequest<Result<bool>>;
