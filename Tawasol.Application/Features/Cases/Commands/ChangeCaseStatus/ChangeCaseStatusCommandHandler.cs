using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.ApproveCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.ChangeCaseStatus;


public class ChangeCaseStatusCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<ChangeCaseStatusCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ChangeCaseStatusCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        @case.TransitionTo(request.Status, actorId: request.UpdatedBy, report: new VerificationReport(@case.Id, request.UpdatedBy, request.ResearcherReport, false)); // Pass actorId

        await unitOfWork.SaveChangesAsync(ct);
        return Result<bool>.Success(true, "Case approved and published successfully.");
    }
}
