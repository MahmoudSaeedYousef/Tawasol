using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Commands.ReviewIdentity;

public class ReviewIdentityCommandHandler(
    IUserRepository userRepository,
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<ReviewIdentityCommand, Result<ReviewIdentityResponseDto>>
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string NotPending = "IDENTITY_NOT_PENDING";

    public async Task<Result<ReviewIdentityResponseDto>> Handle(ReviewIdentityCommand request, CancellationToken ct)
    {
        var user = await userRepository.GetByIdAsync(request.UserId, ct);
        if (user is null)
            return Result<ReviewIdentityResponseDto>.Failure(UserNotFound, "المستخدم مش موجود.");

        if (user.IdentityStatus != UserIdentityStatus.Pending)
            return Result<ReviewIdentityResponseDto>.Failure(NotPending,
                "مفيش صورة بطاقة مستنية مراجعة للمستخدم ده.");

        try
        {
            user.ReviewIdentity(request.Approve, request.Reason, request.ReviewerId, DateTime.UtcNow);
        }
        catch (DomainException ex)
        {
            return Result<ReviewIdentityResponseDto>.Failure(NotPending, ex.Message);
        }

        // تأكيد الهوية بيفك تعليق حالات صاحبها في نفس المعاملة: كل الحالات اللي
        // كانت مستنية الهوية بترجع لقواعد النشر العادية على طول.
        if (request.Approve)
        {
            var heldCases = await caseRepository.GetAwaitingIdentityByCreatorAsync(user.Id, ct);

            foreach (var heldCase in heldCases)
                heldCase.ReleaseIdentityHold();
        }

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyIdentityReviewedAsync(
            user.Id, user.IdentityStatus.ToString(), request.Approve);

        return Result<ReviewIdentityResponseDto>.Success(new ReviewIdentityResponseDto(
            user.Id, user.IdentityStatus.ToString(), user.IdentityRejectedReason));
    }
}
