using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Queries.GetUserDeletionPreview;

public class GetUserDeletionPreviewQueryHandler(IUserDeletionRepository userDeletionRepository)
    : IRequestHandler<GetUserDeletionPreviewQuery, Result<UserDeletionPreviewDto>>
{
    public const string UserNotFound = "USER_NOT_FOUND";

    public async Task<Result<UserDeletionPreviewDto>> Handle(GetUserDeletionPreviewQuery request, CancellationToken ct)
    {
        var plan = await userDeletionRepository.BuildPlanAsync(request.UserId, ct);
        if (plan is null)
            return Result<UserDeletionPreviewDto>.Failure(UserNotFound, "المستخدم مش موجود.");

        return Result<UserDeletionPreviewDto>.Success(new UserDeletionPreviewDto(
            plan.UserId,
            plan.FullName,
            plan.Cases,
            plan.CaseAttachments,
            plan.VerificationReports,
            plan.Donations,
            plan.DonationsOnOwnCases,
            plan.InKindDonations,
            plan.Notifications,
            plan.PointsTransactions,
            plan.RefreshTokens,
            plan.OtherCasesAffected,
            plan.FilesToDelete));
    }
}
