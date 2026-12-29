using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Admin.Commands.AddTestExemption;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.RemoveTestExemption;

public class RemoveTestExemptionCommandHandler(
    ITestExemptionRepository exemptions,
    IUnitOfWork unitOfWork,
    IRateLimitGate gate,
    ILogger<RemoveTestExemptionCommandHandler> logger,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<RemoveTestExemptionCommand, Result<bool>>
{
    public const string NotFound = "TEST_EXEMPTION_NOT_FOUND";

    public async Task<Result<bool>> Handle(RemoveTestExemptionCommand request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Result<bool>.Failure(
                AddTestExemptionCommandHandler.Forbidden, "إدارة استثناءات التجربة للحكيم بس.");

        var exemption = await exemptions.GetByIdAsync(request.Id, ct);
        if (exemption is null)
            return Result<bool>.Failure(NotFound, "الاستثناء ده مش موجود.");

        exemptions.Remove(exemption);
        await unitOfWork.SaveChangesAsync(ct);
        await gate.RefreshAsync(ct);
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyAppSettingChangedAsync("testExemptions");

        logger.LogWarning(
            "Test exemption removed. ExemptionId: {ExemptionId}, RemovedByUserId: {UserId}",
            request.Id, request.ActorId);

        return Result<bool>.Success(true, "تم شيل الاستثناء.");
    }
}
