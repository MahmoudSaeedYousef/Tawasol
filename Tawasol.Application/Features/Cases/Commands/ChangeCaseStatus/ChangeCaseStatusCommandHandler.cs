using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Cases.Commands.ApproveCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.ChangeCaseStatus;


public class ChangeCaseStatusCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<ChangeCaseStatusCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ChangeCaseStatusCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // الحكيم كل الانتقالات، والباحث NeedsResearch → UnableToResearch وبس
        if (!CaseAccess.CanChangeStatus(request.ActorRole, @case.Status, request.Status))
            return Result<bool>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بتغيير الحالة إلى هذه الحالة.");

        var previousStatus = @case.Status.ToString();
        var wasPubliclyVisible = CaseAccess.IsPubliclyVisible(@case);
        @case.TransitionTo(request.Status, actorId: request.UpdatedBy, report: new VerificationReport(@case.Id, request.UpdatedBy, request.ResearcherReport, false)); // Pass actorId

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.UpdatedBy, title: @case.Title, ownerId: @case.CreatedBy);

        // إغلاق/خروج من النشر بيخفيها من قوائم العامة، والدخول
        // للنشر بيظهرها: إشارة إعادة جلب للعامة لو كانت أو بقت
        // ظاهرة ليهم (حدث الحالة نفسه داخلي فيه فاعل وسبب)
        if (wasPubliclyVisible || CaseAccess.IsPubliclyVisible(@case))
            await caseUpdateService.NotifyCaseChangedAsync(
                @case.Id, "StatusChanged", includePublic: true);

        // الخروج من الاكتمال بيغيّر عدد الحالات المكتملة في
        // إحصائيات القرية (الدخول للاكتمال من التأكيد/التسليم
        // وبيبعت الإحصائيات من هناك)
        if (previousStatus == nameof(CaseStatus.Fulfilled)
            && @case.Status != CaseStatus.Fulfilled)
            await caseUpdateService.NotifyVillageStatsUpdatedAsync();

        // نفس مسار الاعتماد لما الحالة بتتحوّل لـ Published من هنا
        if (@case.Status == CaseStatus.Published)
            await caseUpdateService.NotifyCasePublishedAsync(@case.Id, @case.Title, @case.CreatedBy);

        return Result<bool>.Success(true, "Case approved and published successfully.");
    }
}
