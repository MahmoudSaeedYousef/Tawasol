using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Commands.ReviewIdentity;

// قرار الحكيم في صورة البطاقة. الاعتماد بيحذف الصورة: المرجع بيتمسح من
// المستخدم في نفس الحفظ (User.ReviewIdentity) والملف بيتحذف من التخزين عن
// طريق طابور الحذف، زي ما نص الخصوصية المنشور بيقول. الرفض بيحتفظ بالصورة
// لحد ما المستخدم يرفع غيرها، وساعتها القديمة بتتشال وقت الرفع الجديد.
public class ReviewIdentityCommandHandler(
    IUserRepository userRepository,
    ICaseRepository caseRepository,
    IPendingFileDeletionRepository pendingFileDeletionRepository,
    IFileCleanupService fileCleanupService,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    ILogger<ReviewIdentityCommandHandler> logger)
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

        // مسار الصورة بيتلقط قبل القرار، لأن الاعتماد بيمسح المرجع من المستخدم
        var identityImagePath = user.IdentityImageUrl;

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

            // صف طابور الحذف بيتحفظ مع الاعتماد نفسه: لو الحفظ رجع، الصورة
            // بتفضل مربوطة بصاحبها، ولو نجح، الملف ليه صف نرجع نمسحه لو
            // المسح الفوري فشل أو السيرفر وقع قبل ما يتنفذ.
            if (!string.IsNullOrWhiteSpace(identityImagePath))
                await pendingFileDeletionRepository.AddRangeAsync(
                    new[] { new PendingFileDeletion(identityImagePath) }, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // بعد الحفظ بس: حذف الملف فعلياً. أي فشل هنا بيسيب الصف في الطابور
        // والجوب بيعيد المحاولة، فالاعتماد نفسه مايقعش بسبب التخزين.
        if (request.Approve && !string.IsNullOrWhiteSpace(identityImagePath))
        {
            try
            {
                await fileCleanupService.ProcessPendingAsync(500, null, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "اعتمدت هوية المستخدم {UserId} لكن تعذر حذف صورة البطاقة الآن، وهيتعاد من الجوب",
                    user.Id);
            }
        }

        await caseUpdateService.NotifyIdentityReviewedAsync(
            user.Id, user.IdentityStatus.ToString(), request.Approve);

        return Result<ReviewIdentityResponseDto>.Success(new ReviewIdentityResponseDto(
            user.Id, user.IdentityStatus.ToString(), user.IdentityRejectedReason));
    }
}
