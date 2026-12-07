using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.UpdateCaseDetails;

public class UpdateCaseDetailsCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<UpdateCaseDetailsCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(UpdateCaseDetailsCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null) return Result<bool>.Failure("Case not found.");

        try
        {
            @case.UpdateTitle(request.Title);

            if (request.Description != null)
                @case.UpdateDescription(request.Description);
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseUpdatedAsync(@case.Id, @case.Title, @case.Description);

        return Result<bool>.Success(true, "Case updated successfully.");
    }
}
