using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

// حذف الحساب بطلب صاحبه، بقرار محمود المعتمد: طلب موثّق بكلمة السر
// (نظام الدخول كله رقم + كلمة سر، مفيش حسابات OTP من غير كلمة سر)،
// إيقاف فوري، حذف نهائي بعد 30 يوم، والتبرعات والتعهدات والحالات
// بتفضل بسجلات مجهولة بدل ما تتكسر. صورة بطاقة المرفوض بتتمسح بعد
// 30 يوم من الرفض بنفس آلية الجدولة، والمعتمد بتتمسح فوراً أصلاً
// وقت الاعتماد (ReviewIdentityCommandHandler).
public class AccountDeletionService(
    AppDbContext context,
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    ILogger<AccountDeletionService> logger,
    ICaseUpdateService? caseUpdateService = null) : IAccountDeletionService
{
    // مدة الاحتفاظ بصورة بطاقة مرفوضة قبل مسحها، من وقت قرار الرفض.
    public const int RejectedIdentityRetentionDays = 30;

    public async Task<Result<AccountDeletionStatusDto>> RequestAsync(
        Guid userId, string password, DateTime nowUtc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(password))
            return Result<AccountDeletionStatusDto>.Failure(
                AccountDeletionErrors.PasswordRequired, "كلمة السر مطلوبة لتأكيد طلب الحذف.");

        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return Result<AccountDeletionStatusDto>.Failure(
                AccountDeletionErrors.UserNotFound, "المستخدم مش موجود.");

        if (user.IsDeleted)
            return Result<AccountDeletionStatusDto>.Failure(
                AccountDeletionErrors.AlreadyDeleted, "الحساب محذوف بالفعل.");

        // التحقق الفعلي من كلمة السر، والمحاولات الغلط بتتحسب في قفل
        // الحساب زي الدخول بالظبط، فالمسار ده ما يبقاش باب تخمين.
        var signIn = await signInManager.CheckPasswordSignInAsync(
            user, password, lockoutOnFailure: true);

        if (signIn.IsLockedOut)
            return Result<AccountDeletionStatusDto>.Failure(
                AccountDeletionErrors.AccountLocked,
                "الحساب مقفول مؤقتاً بعد محاولات غلط. استنى 15 دقيقة وحاول تاني.");

        if (!signIn.Succeeded)
            return Result<AccountDeletionStatusDto>.Failure(
                AccountDeletionErrors.InvalidPassword, "كلمة السر غلط.");

        // طلب قائم أصلاً: نفس الجدولة الأصلية، الميعاد ما بيتحركش.
        if (user.IsDeletionPending)
            return Result<AccountDeletionStatusDto>.Success(StatusOf(user));

        // حساب معطّل من الحكيم مش بيطلب حذف من التطبيق: الإلغاء أثناء
        // المهلة بيرجع الحساب شغال، فالمعطّل طريقه الدعم عشان التعطيل
        // ما يتلغيش من باب الحذف.
        if (!user.IsActive)
            return Result<AccountDeletionStatusDto>.Failure(
                AccountDeletionErrors.AccountSuspended,
                "الحساب موقوف من الإدارة. كلّم دعم واصل عشان طلب الحذف.");

        // آخر حكيم ما يقدرش يحذف حسابه ويقفل النظام على الكل.
        var roles = await userManager.GetRolesAsync(user);
        if (roles.Contains(CaseAccess.HakimRole))
        {
            var hakims = await userManager.GetUsersInRoleAsync(CaseAccess.HakimRole);
            var otherActiveHakims = hakims.Count(h =>
                h.Id != user.Id && h.IsActive && !h.IsDeletionPending && !h.IsDeleted);
            if (otherActiveHakims == 0)
                return Result<AccountDeletionStatusDto>.Failure(
                    AccountDeletionErrors.LastHakim,
                    "ده آخر حساب حكيم شغال في النظام، مينفعش يتحذف. عيّن حكيم تاني الأول.");
        }

        user.RequestDeletion(nowUtc);

        // إيقاف فوري كامل: كل رموز التجديد بتتبطل، توكن الإشعارات
        // اتمسح في RequestDeletion، وختم الأمان بيتبدل. توكن الدخول
        // الحالي (15 دقيقة) بيوقفه وسيط الحماية في الـAPI من أول طلب.
        var refreshTokens = await context.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in refreshTokens)
            token.Revoke(RefreshTokenRevocationReason.AccountDeletion, nowUtc);

        user.SecurityStamp = Guid.NewGuid().ToString();

        await context.SaveChangesAsync(ct);

        // قائمة مستخدمين الحكيم وباقي أجهزة صاحب الحساب يتحدثوا
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyUserUpdatedAsync(userId, "DeletionRequested");

        logger.LogWarning(
            "طلب حذف حساب: {UserId} طلب الحذف، الحساب اتوقف فوراً، " +
            "والتنفيذ النهائي {ScheduledDeletionAt}. اتبطل {Tokens} رمز تجديد",
            userId, user.ScheduledDeletionAt, refreshTokens.Count);

        return Result<AccountDeletionStatusDto>.Success(
            StatusOf(user),
            "اتسجل طلب حذف الحساب واتوقف فوراً. الحذف النهائي بعد 30 يوم، " +
            "وتقدر تلغي الطلب قبلها بدخول موثّق.");
    }

    public async Task<Result<AccountDeletionStatusDto>> GetAsync(
        Guid userId, CancellationToken ct = default)
    {
        var user = await context.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null || !user.IsDeletionPending)
            return Result<AccountDeletionStatusDto>.Failure(
                AccountDeletionErrors.NotRequested, "مفيش طلب حذف حساب قائم.");

        return Result<AccountDeletionStatusDto>.Success(StatusOf(user));
    }

    public async Task<Result<AccountDeletionCancelledDto>> CancelAsync(
        Guid userId, DateTime nowUtc, CancellationToken ct = default)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.IsDeletionPending)
            return Result<AccountDeletionCancelledDto>.Failure(
                AccountDeletionErrors.NotRequested, "مفيش طلب حذف حساب قائم.");

        // المهلة خلصت: حتى لو الجوب لسه ما نفذش، الإلغاء اتقفل.
        if (user.ScheduledDeletionAt.HasValue && nowUtc >= user.ScheduledDeletionAt.Value)
            return Result<AccountDeletionCancelledDto>.Failure(
                AccountDeletionErrors.AlreadyDue,
                "مهلة إلغاء طلب الحذف خلصت، والحذف النهائي هيتنفذ.");

        user.CancelDeletion();
        await context.SaveChangesAsync(ct);

        if (caseUpdateService is not null)
            await caseUpdateService.NotifyUserUpdatedAsync(userId, "DeletionCancelled");

        logger.LogWarning("إلغاء طلب حذف حساب: {UserId} لغى الطلب ورجع الحساب شغال", userId);

        return Result<AccountDeletionCancelledDto>.Success(
            new AccountDeletionCancelledDto("cancelled"),
            "اتلغى طلب حذف الحساب، وحسابك رجع شغال.");
    }

    public async Task<AccountAccessState> GetAccessStateAsync(
        Guid userId, CancellationToken ct = default)
    {
        var state = await context.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.DeletionRequestedAt, u.DeletedAt, u.IsActive, u.SuspendedAt })
            .FirstOrDefaultAsync(ct);

        if (state is null || state.DeletedAt.HasValue)
            return AccountAccessState.Deleted;

        if (state.DeletionRequestedAt.HasValue)
            return AccountAccessState.DeletionPending;

        // إيقاف الحكيم فوري حتى على توكن لسه ساري (قرار 18).
        // المنتظر موافقة التسجيل حسابه نشط فما بيتحبسش هنا.
        return !state.IsActive || state.SuspendedAt.HasValue
            ? AccountAccessState.Suspended
            : AccountAccessState.Normal;
    }

    public async Task<AccountDeletionRunResult> ProcessDueAsync(
        DateTime nowUtc, CancellationToken ct = default)
    {
        var filesQueued = 0;
        var accountsDeleted = 0;

        var dueUserIds = await context.Users.AsNoTracking()
            .Where(u => u.DeletedAt == null
                        && u.ScheduledDeletionAt != null
                        && u.ScheduledDeletionAt <= nowUtc)
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var userId in dueUserIds)
        {
            // كل حساب في معاملته: فشل حساب ما يوقفش الباقي، والمستحق
            // اللي فشل بيفضل مستحق للتشغيلة الجاية.
            try
            {
                filesQueued += await ExecuteDeletionAsync(userId, nowUtc, ct);
                accountsDeleted++;

                // الحذف النهائي اتنفذ: قائمة الحكيم تتحدث صامت
                if (caseUpdateService is not null)
                    await caseUpdateService.NotifyUserUpdatedAsync(userId, "Deleted");
            }
            catch (Exception ex)
            {
                context.ChangeTracker.Clear();
                logger.LogError(ex,
                    "فشل تنفيذ حذف الحساب {UserId}، وهيتعاد في التشغيلة الجاية", userId);
            }
        }

        var rejectedImagesDeleted = await DeleteExpiredRejectedIdentityImagesAsync(nowUtc, ct);
        filesQueued += rejectedImagesDeleted;

        return new AccountDeletionRunResult(accountsDeleted, rejectedImagesDeleted, filesQueued);
    }

    // تنفيذ حذف حساب واحد: إخفاء الهوية ومسح البيانات الشخصية، مع
    // بقاء السجلات المالية والحالات مجهولة. بيرجع عدد الملفات اللي
    // دخلت طابور الحذف في نفس المعاملة.
    private async Task<int> ExecuteDeletionAsync(Guid userId, DateTime nowUtc, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.IsDeleted
            || !user.ScheduledDeletionAt.HasValue
            || user.ScheduledDeletionAt.Value > nowUtc)
        {
            await transaction.RollbackAsync(ct);
            return 0;
        }

        var filePaths = new List<string>();
        if (!string.IsNullOrWhiteSpace(user.IdentityImageUrl))
            filePaths.Add(user.IdentityImageUrl!);

        // التبرعات المالية: السجل بيفضل مجهول، والإيصالات بتتمسح.
        var donations = await context.Donations
            .Where(d => d.DonorId == userId)
            .ToListAsync(ct);
        foreach (var donation in donations)
            filePaths.AddRange(donation.AnonymizeDonor(nowUtc));

        // التعهدات العينية: نفس القاعدة، وصورة التسليم بتفضل.
        var inKindDonations = await context.InKindDonations
            .Where(d => d.DonorId == userId)
            .ToListAsync(ct);
        foreach (var pledge in inKindDonations)
            filePaths.AddRange(pledge.AnonymizeDonor());

        // الحالات اللي أنشأها: بتفضل كسجل لجنة مع حجب الاسم والتواصل
        // ومسح التفاصيل الحساسة والموقع الدقيق.
        var cases = await context.Cases
            .Where(c => c.CreatedBy == userId)
            .ToListAsync(ct);
        foreach (var @case in cases)
            @case.AnonymizeCreator();

        // بيانات شخصية وتشغيلية بتتمسح نهائياً: إشعارات ومحاولات
        // تسليمها، بانر الرئيسية، نقاط، رموز تجديد، وأدوار ومطالبات
        // ودخولات Identity. تقارير البحث وأحداث الحالات بتفضل مربوطة
        // بشاهد القبر المجهول كسجل لجنة.
        var deliveryAttempts = await context.NotificationDeliveryAttempts
            .Where(a => a.UserId == userId)
            .ToListAsync(ct);
        context.NotificationDeliveryAttempts.RemoveRange(deliveryAttempts);

        var notifications = await context.Notifications
            .Where(n => n.UserId == userId)
            .ToListAsync(ct);
        context.Notifications.RemoveRange(notifications);

        var bannerStates = await context.HomeBannerStates
            .Where(s => s.UserId == userId)
            .ToListAsync(ct);
        context.HomeBannerStates.RemoveRange(bannerStates);

        var points = await context.PointsTransactions
            .Where(p => p.UserId == userId)
            .ToListAsync(ct);
        context.PointsTransactions.RemoveRange(points);

        var refreshTokens = await context.RefreshTokens
            .Where(t => t.UserId == userId)
            .ToListAsync(ct);
        context.RefreshTokens.RemoveRange(refreshTokens);

        var userRoles = await context.UserRoles
            .Where(r => r.UserId == userId)
            .ToListAsync(ct);
        context.UserRoles.RemoveRange(userRoles);

        var userClaims = await context.UserClaims
            .Where(c => c.UserId == userId)
            .ToListAsync(ct);
        context.UserClaims.RemoveRange(userClaims);

        var userLogins = await context.UserLogins
            .Where(l => l.UserId == userId)
            .ToListAsync(ct);
        context.UserLogins.RemoveRange(userLogins);

        var userTokens = await context.UserTokens
            .Where(t => t.UserId == userId)
            .ToListAsync(ct);
        context.UserTokens.RemoveRange(userTokens);

        // طابور حذف الملفات بيتكتب في نفس المعاملة: لو الحفظ رجع،
        // مفيش ملفات هتتشال، ولو نجح كل ملف ليه صف إعادة محاولة.
        var distinctFiles = filePaths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var path in distinctFiles)
            context.PendingFileDeletions.Add(new PendingFileDeletion(path));

        user.Anonymize(nowUtc);

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.LogWarning(
            "تنفيذ حذف حساب: {UserId} اتجهّلت هويته نهائياً. " +
            "تبرعات مجهولة: {Donations}، تعهدات: {Pledges}، حالات: {Cases}، ملفات في الطابور: {Files}",
            userId, donations.Count, inKindDonations.Count, cases.Count, distinctFiles.Count);

        return distinctFiles.Count;
    }

    // صور بطاقات مرفوضة عدّى 30 يوم على رفضها: المرجع بيتمسح والملف
    // يدخل طابور الحذف. المعتمد صورتها اتمسحت فوراً وقت الاعتماد
    // فمش بتظهر هنا أصلاً، والمستنية مراجعة ما بتتلمسش.
    private async Task<int> DeleteExpiredRejectedIdentityImagesAsync(
        DateTime nowUtc, CancellationToken ct)
    {
        var cutoff = nowUtc.AddDays(-RejectedIdentityRetentionDays);

        var expired = await context.Users
            .Where(u => u.IdentityStatus == UserIdentityStatus.Rejected
                        && u.IdentityImageUrl != null
                        && u.IdentityReviewedAt != null
                        && u.IdentityReviewedAt <= cutoff)
            .ToListAsync(ct);

        if (expired.Count == 0)
            return 0;

        var queued = 0;
        foreach (var user in expired)
        {
            var path = user.ClearRejectedIdentityImage();
            if (!string.IsNullOrWhiteSpace(path))
            {
                context.PendingFileDeletions.Add(new PendingFileDeletion(path));
                queued++;
            }
        }

        await context.SaveChangesAsync(ct);

        logger.LogWarning(
            "مسح صور بطاقات مرفوضة: {Count} صورة عدّى {Days} يوم على رفضها ودخلت طابور الحذف",
            queued, RejectedIdentityRetentionDays);

        return queued;
    }

    private static AccountDeletionStatusDto StatusOf(User user) => new(
        "scheduled",
        user.DeletionRequestedAt!.Value,
        user.ScheduledDeletionAt!.Value);
}
