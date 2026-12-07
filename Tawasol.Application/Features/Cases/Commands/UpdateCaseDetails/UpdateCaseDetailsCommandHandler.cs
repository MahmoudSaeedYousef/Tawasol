using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.UpdateCaseDetails;

public class UpdateCaseDetailsCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<UpdateCaseDetailsCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(UpdateCaseDetailsCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null) return Result<bool>.Failure("Case not found.");

        // الملكية: الحكيم يعدّل الحالات اللي أنشأها هو بس
        if (@case.CreatedBy != request.ActorId)
            return Result<bool>.Failure("Only the Hakim who created this case can edit it.");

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

        return Result<bool>.Success(true, "Case updated successfully.");
    }
}
