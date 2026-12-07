using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Cases.Commands.ChangeCaseStatus;

public record ChangeCaseStatusCommand(Guid CaseId,CaseStatus Status, Guid UpdatedBy, string? ResearcherReport, string? ActorRole = null) : IRequest<Result<bool>>;
