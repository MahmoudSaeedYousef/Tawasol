using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Commands.DeleteUser;

// حذف نهائي لمستخدم تجريبي: صفوف الداتابيز في ترانزاكشن واحدة، وبعد الـ commit
// بس الملفات بتدخل طابور حذف بيتنفذ فوراً، ولو فشل بيتعاد تلقائياً من الجوب.
// حماية: مفيش حذف لحساب حكيم ولا لنفسك ولا لآخر حكيم في النظام.
public class DeleteUserCommandHandler(
    IUserRepository userRepository,
    IUserDeletionRepository userDeletionRepository,
    IPendingFileDeletionRepository pendingFileDeletionRepository,
    IFileCleanupService fileCleanupService,
    IOptions<UserDeletionOptions> options,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    ILogger<DeleteUserCommandHandler> logger)
    : IRequestHandler<DeleteUserCommand, Result<DeleteUserResponseDto>>
{
    public const string Disabled = "USER_DELETION_DISABLED";
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string Self = "USER_DELETE_SELF";
    public const string IsHakim = "USER_IS_HAKIM";
    public const string LastHakim = "USER_LAST_HAKIM";
    public const string Failed = "USER_DELETION_FAILED";

    public async Task<Result<DeleteUserResponseDto>> Handle(DeleteUserCommand request, CancellationToken ct)
    {
        // حاجز أمان: الحذف مقفول في الإنتاج افتراضياً، مش تحذير في الرد
        if (!options.Value.Enabled)
            return Result<DeleteUserResponseDto>.Failure(Disabled,
                "الحذف النهائي للمستخدمين متقفل في البيئة دي. يفتح من إعداد DangerousOperations:UserDeletion:Enabled.");

        if (request.TargetUserId == request.ActorId)
            return Result<DeleteUserResponseDto>.Failure(Self, "مش هينفع تحذف حسابك أنت.");

        var user = await userRepository.GetByIdAsync(request.TargetUserId, ct);
        if (user is null)
            return Result<DeleteUserResponseDto>.Failure(UserNotFound, "المستخدم مش موجود.");

        var roles = await userRepository.GetRolesAsync(request.TargetUserId, ct);
        if (roles.Contains(CaseAccess.HakimRole))
        {
            var hakims = await userRepository.CountInRoleAsync(CaseAccess.HakimRole, ct);

            return hakims <= 1
                ? Result<DeleteUserResponseDto>.Failure(LastHakim,
                    "ده آخر حساب حكيم في النظام، مينفعش يتحذف.")
                : Result<DeleteUserResponseDto>.Failure(IsHakim,
                    "حساب الحكيم مينفعش يتحذف من هنا.");
        }

        var plan = await userDeletionRepository.BuildPlanAsync(request.TargetUserId, ct);
        if (plan is null)
            return Result<DeleteUserResponseDto>.Failure(UserNotFound, "المستخدم مش موجود.");

        var filePaths = plan.FilePaths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        int recalculated;

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            recalculated = await userDeletionRepository.DeleteAsync(plan, ct);

            // طابور الملفات بيتكتب مع نفس الحذف: لو الداتابيز رجعت، مفيش ملفات
            // هتتشال، ولو نجحت، كل ملف ليه صف نعرف نرجع نمسحه لو المسح فشل
            if (filePaths.Count > 0)
                await pendingFileDeletionRepository.AddRangeAsync(
                    filePaths.Select(p => new PendingFileDeletion(p)), ct);

            await unitOfWork.CommitTransactionAsync(ct);
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            logger.LogError(ex, "فشل حذف المستخدم {TargetUserId}، واترجعت كل التغييرات", request.TargetUserId);
            return Result<DeleteUserResponseDto>.Failure(Failed, "فشل حذف المستخدم، ولم يتغير أي شيء.");
        }

        // بعد الـ commit بس: الملفات. أي فشل هنا بيسيب الصفوف في الطابور للجوب.
        var cleanup = new FileCleanupResult(0, 0);
        try
        {
            cleanup = await fileCleanupService.ProcessPendingAsync(500, null, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "الصفوف اتشالت لكن تعذر تشغيل حذف ملفات المستخدم {TargetUserId} الآن، وهيتعاد من الجوب",
                request.TargetUserId);
        }

        // سجل العملية: مين حذف مين، امتى، وكم حاجة اتمسحت
        logger.LogWarning(
            "حذف نهائي لمستخدم: الحكيم {ActorId} حذف {TargetUserId} ({FullName}) في {DeletedAt}. " +
            "حالات: {Cases}، تبرعات: {Donations}، تعهدات عينية: {InKind}، إشعارات: {Notifications}، ملفات: {Files}",
            request.ActorId, plan.UserId, plan.FullName, DateTime.UtcNow,
            plan.Cases, plan.TotalDonations, plan.InKindDonations, plan.Notifications, filePaths.Count);

        await caseUpdateService.NotifyUserUpdatedAsync(request.TargetUserId, "Deleted");

        return Result<DeleteUserResponseDto>.Success(new DeleteUserResponseDto(
            plan.UserId,
            plan.Cases,
            plan.TotalDonations,
            plan.InKindDonations,
            plan.Notifications,
            plan.PointsTransactions,
            filePaths.Count,
            cleanup.Deleted,
            Math.Max(0, filePaths.Count - cleanup.Deleted),
            recalculated), "تم حذف المستخدم وكل بياناته نهائياً.");
    }
}
