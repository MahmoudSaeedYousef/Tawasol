using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.RejectCase;

public class RejectCaseCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<RejectCaseCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RejectCaseCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        var previousStatus = @case.Status.ToString();
        @case.TransitionTo(CaseStatus.Rejected, rejectionReason: request.Reason, actorId: request.RejectedBy); // Pass actorId
        
        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.RejectedBy, request.Reason, @case.Title);
        return Result<bool>.Success(true, "Case rejected successfully.");
    }
}
