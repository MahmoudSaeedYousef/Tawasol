using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Features.Notifications.Decision;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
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
    INotificationRepository notificationRepository,
    ISmartNotificationService smartNotifications,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    ILogger<ReviewIdentityCommandHandler> logger,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<ReviewIdentityCommand, Result<ReviewIdentityResponseDto>>
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string NotPending = "IDENTITY_NOT_PENDING";
    public const string RejectionReasonRequired = "IDENTITY_REJECTION_REASON_REQUIRED";

    public async Task<Result<ReviewIdentityResponseDto>> Handle(ReviewIdentityCommand request, CancellationToken ct)
    {
        // سبب رفض الهوية إلزامي فرضًا من الباك إند (قرار 17)
        if (!request.Approve && string.IsNullOrWhiteSpace(request.Reason))
            return Result<ReviewIdentityResponseDto>.Failure(
                RejectionReasonRequired, "سبب رفض الهوية لازم يتكتب.");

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

        // إشعار صاحب الهوية المحفوظ بيتحفظ مع القرار نفسه: سبب الرفض كامل
        // جوه التطبيق، والـpush على شاشة القفل عام من غير سبب.
        var text = request.Approve
            ? NotificationTemplates.IdentityApproved(user.PreferredLanguage)
            : NotificationTemplates.IdentityRejected(
                user.PreferredLanguage, user.IdentityRejectedReason);
        var ownerNotification = new Notification(user.Id, text.Title, text.Message);
        await notificationRepository.AddAsync(ownerNotification, ct);

        // قرار المحرك بيتسجل على صف الـoutbox مع قرار الهوية في
        // نفس الحفظ، ونص الـpush عام من غير سبب. الإرسال من
        // العامل الخلفي بعد الحفظ بس.
        await smartNotifications.NotifyAsync(
            ownerNotification, user.DeviceToken,
            new NotificationEventContext(
                request.Approve
                    ? PushNotificationData.IdentityApproved
                    : PushNotificationData.IdentityRejected,
                NotificationRecipientRelation.AccountOwner,
                NotificationPriority.Personal,
                EventKey: $"identity_decision:{ownerNotification.Id}",
                NotificationsEnabled: user.NotificationsEnabled,
                Language: user.PreferredLanguage),
            ct);

        await unitOfWork.SaveChangesAsync(ct);

        // البث بعد الحفظ بس، وفشله ما يوقعش قرار اتحفظ.
        try
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                ownerNotification.UserId, ownerNotification.Id,
                ownerNotification.Title, ownerNotification.Message,
                ownerNotification.Type, ownerNotification.EventKey,
                ownerNotification.SurfaceKey, ownerNotification.CaseId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر تنبيه المستخدم {UserId} بقرار الهوية", user.Id);
        }

        // الهوية خرجت من طابور الحكيم: العدد المجمّع يتحدّث على طول
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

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

        try
        {
            await caseUpdateService.NotifyIdentityReviewedAsync(
                user.Id, user.IdentityStatus.ToString(), request.Approve);
        }
        catch (Exception ex)
        {
            // فشل البث ما يبوظش قرار هوية اتحفظ خلاص.
            logger.LogWarning(ex, "تعذر بث قرار الهوية للمستخدم {UserId}", user.Id);
        }

        return Result<ReviewIdentityResponseDto>.Success(new ReviewIdentityResponseDto(
            user.Id, user.IdentityStatus.ToString(), user.IdentityRejectedReason));
    }
}
