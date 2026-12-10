using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.CloseCase;

public class CloseCaseCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<CloseCaseCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(CloseCaseCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        var previousStatus = @case.Status.ToString();
        @case.CloseCase(request.ClosedBy); // Call the domain method to close the case
        
        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.ClosedBy, title: @case.Title);

        // عدد الحالات المغلقة اتغير، فالإحصائيات بتتحدث كمان
        await caseUpdateService.NotifyVillageStatsUpdatedAsync();
        return Result<bool>.Success(true, "Case closed successfully.");
    }
}
