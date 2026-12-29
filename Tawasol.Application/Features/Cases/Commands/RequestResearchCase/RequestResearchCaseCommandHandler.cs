using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.ApproveCase;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.RequestResearchCase;

public class RequestResearchCaseCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<RequestResearchCaseCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RequestResearchCaseCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        var previousStatus = @case.Status.ToString();
        @case.TransitionTo(CaseStatus.NeedsResearch, actorId: request.UpdatedBy); // Pass actorId
        
        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.UpdatedBy, title: @case.Title, ownerId: @case.CreatedBy);
        await caseUpdateService.NotifyCaseResearchRequestedAsync(@case.Id, request.UpdatedBy);

        // طلب بحث للباحثين: محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت.
        // والحالة خرجت من «جديدة» عند الحكيم فعدده يتحدّث كمان.
        if (reviewQueueNotifier is not null)
        {
            await reviewQueueNotifier.RefreshResearcherQueueAsync(ct);
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);
        }
        return Result<bool>.Success(true, "Case assigned to research successfully.");
    }
}
