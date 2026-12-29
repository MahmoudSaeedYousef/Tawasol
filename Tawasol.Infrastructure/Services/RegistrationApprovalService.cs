using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

// موافقة الحكيم على طلبات التسجيل واسترداد كلمة السر (قرارا محمود
// 2 و12، 2026-12-19). مفيش OTP خالص: التسجيل طلب عند الحكيم،
// والاسترداد طلب عنده وموافقته رابط 30 دقيقة استخدام واحد بياخده
// الحكيم مرة واحدة ويبعته واتساب (الهاش بس اللي بيتخزن).
public class RegistrationApprovalService(
    AppDbContext context,
    UserManager<User> userManager,
    ISmartNotificationService smartNotifications,
    ICaseUpdateService caseUpdateService,
    ILogger<RegistrationApprovalService> logger,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRegistrationApprovalService
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string NotPending = "REGISTRATION_NOT_PENDING";
    public const string ReasonRequired = "REJECTION_REASON_REQUIRED";
    public const string ResetRequestNotFound = "PASSWORD_RESET_REQUEST_NOT_FOUND";
    public const string ResetNotPending = "PASSWORD_RESET_NOT_PENDING";
    public const string ResetLinkInvalid = "RESET_LINK_INVALID";
    public const string ResetLinkExpired = "RESET_LINK_EXPIRED";
    public const string ResetLinkUsed = "RESET_LINK_USED";

    // سقف طلبات الاسترداد لحساب واحد في 24 ساعة: حماية من إغراق
    // طابور الحكيم، والرد العام ما بيبينش إن السقف اتعدى.
    private const int MaxResetRequestsPerDay = 3;

    private const string GenericResetMessage =
        "لو الرقم ده مسجل عندنا، طلبك وصل للحكيم. بعد موافقته هيوصلك رابط تعيين كلمة سر جديدة صالح 30 دقيقة.";

    public async Task<Result<List<RegistrationRequestDto>>> ListRegistrationRequestsAsync(
        string? status, CancellationToken ct = default)
    {
        var wanted = UserRegistrationStatus.PendingApproval;
        if (!string.IsNullOrWhiteSpace(status)
            && Enum.TryParse<UserRegistrationStatus>(status.Trim(), ignoreCase: true, out var parsed))
            wanted = parsed;

        var users = await context.Users.AsNoTracking()
            .Where(u => u.RegistrationStatus == wanted && u.DeletedAt == null)
            .OrderBy(u => u.CreatedAt)
            .ToListAsync(ct);

        return Result<List<RegistrationRequestDto>>.Success(
            users.Select(ToDto).ToList());
    }

    public async Task<Result<RegistrationRequestDto>> ReviewRegistrationAsync(
        Guid userId, bool approve, string? reason, Guid reviewerId,
        CancellationToken ct = default)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.IsDeleted)
            return Result<RegistrationRequestDto>.Failure(UserNotFound, "المستخدم مش موجود.");

        if (!approve && string.IsNullOrWhiteSpace(reason))
            return Result<RegistrationRequestDto>.Failure(
                ReasonRequired, "سبب رفض طلب التسجيل مطلوب.");

        try
        {
            user.ReviewRegistration(approve, reason, reviewerId, DateTime.UtcNow);
        }
        catch (DomainException ex)
        {
            return Result<RegistrationRequestDto>.Failure(NotPending, ex.Message);
        }

        var text = approve
            ? NotificationTemplates.RegistrationApproved(user.PreferredLanguage)
            : NotificationTemplates.RegistrationRejected(
                user.PreferredLanguage, user.RegistrationRejectedReason);
        var notification = new Notification(user.Id, text.Title, text.Message);
        context.Notifications.Add(notification);

        await smartNotifications.NotifyAsync(
            notification, user.DeviceToken,
            new NotificationEventContext(
                approve
                    ? PushNotificationData.RegistrationApproved
                    : PushNotificationData.RegistrationRejected,
                NotificationRecipientRelation.AccountOwner,
                NotificationPriority.Personal,
                EventKey: $"registration_decision:{notification.Id}",
                NotificationsEnabled: user.NotificationsEnabled,
                Language: user.PreferredLanguage),
            ct);

        await context.SaveChangesAsync(ct);
        await BroadcastAsync(notification);
        // إشارة حسم لشاشات الحكيم وصاحب الطلب (معرّف وقرار بس،
        // سبب الرفض في الإشعار المحفوظ لصاحبه بس)
        await caseUpdateService.NotifyRegistrationRequestReviewedAsync(user.Id, approve);
        await RefreshQueueAsync(ct);

        logger.LogInformation(
            "قرار طلب تسجيل: {UserId} {Decision} بواسطة {ReviewerId}",
            user.Id, approve ? "موافقة" : "رفض", reviewerId);

        return Result<RegistrationRequestDto>.Success(
            ToDto(user),
            approve ? "تمت الموافقة على الحساب." : "اترفض طلب التسجيل واتبلغ صاحبه بالسبب.");
    }

    public async Task<Result<bool>> RequestPasswordResetAsync(
        string phoneNumber, CancellationToken ct = default)
    {
        // الرد واحد في كل الحالات: المسار ما يكشفش الرقم مسجل أو لأ
        var variants = PhoneNumber.Variants(phoneNumber);
        if (variants.Count == 0)
            return Result<bool>.Success(true, GenericResetMessage);

        var user = await context.Users.AsNoTracking()
            .FirstOrDefaultAsync(
                u => variants.Contains(u.PhoneNumber!) || variants.Contains(u.UserName!), ct);

        if (user is null || user.IsDeleted || user.IsDeletionPending)
            return Result<bool>.Success(true, GenericResetMessage);

        var now = DateTime.UtcNow;

        // طلب مستني أصلًا: ما نكررش الطلب في طابور الحكيم
        var hasPending = await context.PasswordResetRequests.AnyAsync(
            r => r.UserId == user.Id && r.Status == PasswordResetRequestStatus.Pending, ct);
        if (hasPending)
            return Result<bool>.Success(true, GenericResetMessage);

        var recentCount = await context.PasswordResetRequests.CountAsync(
            r => r.UserId == user.Id && r.RequestedAtUtc >= now.AddHours(-24), ct);
        if (recentCount >= MaxResetRequestsPerDay)
            return Result<bool>.Success(true, GenericResetMessage);

        var resetRequest = new PasswordResetRequest(user.Id, now);
        context.PasswordResetRequests.Add(resetRequest);
        await context.SaveChangesAsync(ct);
        // إشارة للحكيم بس بمعرّفات: الرد العام للطالب ما اتغيرش
        // ولسه ما بيكشفش الرقم مسجل أو لأ
        await caseUpdateService.NotifyPasswordResetRequestCreatedAsync(
            resetRequest.Id, user.Id);
        await RefreshQueueAsync(ct);

        return Result<bool>.Success(true, GenericResetMessage);
    }

    public async Task<Result<List<PasswordResetRequestDto>>> ListPasswordResetRequestsAsync(
        CancellationToken ct = default)
    {
        var rows = await context.PasswordResetRequests.AsNoTracking()
            .Where(r => r.Status == PasswordResetRequestStatus.Pending)
            .OrderBy(r => r.RequestedAtUtc)
            .Join(context.Users.AsNoTracking(),
                r => r.UserId, u => u.Id,
                (r, u) => new { Request = r, User = u })
            .ToListAsync(ct);

        return Result<List<PasswordResetRequestDto>>.Success(rows
            .Select(x => new PasswordResetRequestDto(
                x.Request.Id,
                x.User.Id,
                x.User.FullName,
                x.User.PhoneNumber ?? string.Empty,
                x.User.Village,
                x.Request.Status.ToString(),
                x.Request.RequestedAtUtc))
            .ToList());
    }

    public async Task<Result<PasswordResetApprovalDto>> ReviewPasswordResetAsync(
        Guid requestId, bool approve, string? reason, Guid reviewerId,
        CancellationToken ct = default)
    {
        var request = await context.PasswordResetRequests
            .FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null)
            return Result<PasswordResetApprovalDto>.Failure(
                ResetRequestNotFound, "طلب الاسترداد مش موجود.");

        var now = DateTime.UtcNow;
        string? token = null;

        try
        {
            if (approve)
            {
                token = GenerateToken();
                request.Approve(reviewerId, HashToken(token), now);
            }
            else
            {
                request.Reject(reviewerId, reason, now);
            }
        }
        catch (DomainException ex)
        {
            return Result<PasswordResetApprovalDto>.Failure(ResetNotPending, ex.Message);
        }

        Notification? notification = null;
        if (approve)
        {
            var user = await context.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
            if (user is not null)
            {
                // إشعار من غير الرابط: الرابط سر بيروح واتساب من
                // الحكيم، والمحفوظ ما ينفعش يبقى نسخة تانية منه
                var text = NotificationTemplates.PasswordResetApproved(user.PreferredLanguage);
                notification = new Notification(user.Id, text.Title, text.Message);
                context.Notifications.Add(notification);

                await smartNotifications.NotifyAsync(
                    notification, user.DeviceToken,
                    new NotificationEventContext(
                        PushNotificationData.PasswordResetApproved,
                        NotificationRecipientRelation.AccountOwner,
                        NotificationPriority.Personal,
                        EventKey: $"password_reset_approved:{request.Id}",
                        ExpiresAtUtc: request.TokenExpiresAtUtc,
                        NotificationsEnabled: user.NotificationsEnabled,
                        Language: user.PreferredLanguage),
                    ct);
            }
        }

        await context.SaveChangesAsync(ct);
        if (notification is not null)
            await BroadcastAsync(notification);
        // إشارة حسم من غير رابط ولا سبب (الرفض مالوش إشعار محفوظ
        // أصلًا، فدي الإشارة الوحيدة اللي توصل لصاحب الطلب)
        await caseUpdateService.NotifyPasswordResetRequestReviewedAsync(
            request.Id, request.UserId, approve);
        await RefreshQueueAsync(ct);

        logger.LogInformation(
            "قرار طلب استرداد كلمة سر: {RequestId} {Decision} بواسطة {ReviewerId}",
            request.Id, approve ? "موافقة" : "رفض", reviewerId);

        return Result<PasswordResetApprovalDto>.Success(
            new PasswordResetApprovalDto(
                request.Id,
                request.Status.ToString(),
                token,
                token is null ? null : $"/reset-password?token={token}",
                request.TokenExpiresAtUtc),
            approve
                ? "ابعت الرابط ده للمستخدم واتساب، صالح 30 دقيقة واستخدام واحد."
                : "اترفض طلب الاسترداد.");
    }

    public async Task<Result<PasswordResetValidateDto>> ValidatePasswordResetTokenAsync(
        string token, CancellationToken ct = default)
    {
        var request = await FindByTokenAsync(token, ct);
        if (request is null || request.Status != PasswordResetRequestStatus.Approved)
            return Result<PasswordResetValidateDto>.Success(
                new PasswordResetValidateDto(false, false));

        var expired = request.IsTokenExpired(DateTime.UtcNow);
        return Result<PasswordResetValidateDto>.Success(
            new PasswordResetValidateDto(!expired, expired),
            expired
                ? "انتهت مهلة رابط تعيين كلمة السر. اعمل طلب استرداد جديد."
                : "الرابط صالح.");
    }

    public async Task<Result<bool>> ConfirmPasswordResetAsync(
        string token, string newPassword, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            return Result<bool>.Failure(
                "PASSWORD_TOO_SHORT", "كلمة السر الجديدة لازم تكون 6 حروف أو أرقام على الأقل.");

        var request = await FindByTokenAsync(token, ct);
        if (request is null)
            return Result<bool>.Failure(ResetLinkInvalid,
                "رابط تعيين كلمة السر مش صالح. اعمل طلب استرداد جديد.");

        if (request.Status == PasswordResetRequestStatus.Used)
            return Result<bool>.Failure(ResetLinkUsed,
                "الرابط ده اتستخدم قبل كده. اعمل طلب استرداد جديد لو لسه محتاج.");

        if (request.Status != PasswordResetRequestStatus.Approved
            || request.IsTokenExpired(DateTime.UtcNow))
            return Result<bool>.Failure(ResetLinkExpired,
                "انتهت مهلة رابط تعيين كلمة السر. اعمل طلب استرداد جديد.");

        var user = await userManager.FindByIdAsync(request.UserId.ToString());
        if (user is null || user.IsDeleted)
            return Result<bool>.Failure(ResetLinkInvalid,
                "رابط تعيين كلمة السر مش صالح. اعمل طلب استرداد جديد.");

        // تعيين كلمة السر من Identity نفسه عشان قواعدها وهاشها
        // يفضلوا من مكان واحد
        var identityToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var reset = await userManager.ResetPasswordAsync(user, identityToken, newPassword);
        if (!reset.Succeeded)
            return Result<bool>.Failure(
                reset.Errors.Select(e => e.Description).ToList(),
                "تعذر تعيين كلمة السر الجديدة.");

        // كل الجلسات القديمة بتتقفل: اللي نسي كلمة السر ممكن يكون
        // حسابه مفتوح عند غيره
        var now = DateTime.UtcNow;
        var refreshTokens = await context.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var refreshToken in refreshTokens)
            refreshToken.Revoke(RefreshTokenRevocationReason.PasswordChanged, now);

        user.SecurityStamp = Guid.NewGuid().ToString();
        request.MarkUsed(now);
        await context.SaveChangesAsync(ct);

        // جلسات قديمة اتقفلت: إشارة أمان لصاحب الحساب بس
        await caseUpdateService.NotifyAccountSecurityChangedAsync(
            user.Id, "PasswordReset");

        logger.LogInformation(
            "اتعينت كلمة سر جديدة برابط استرداد: {UserId}، واتقفل {Count} رمز تجديد",
            user.Id, refreshTokens.Count);

        return Result<bool>.Success(true,
            "اتعينت كلمة السر الجديدة. سجّل دخولك بيها دلوقتي.");
    }

    private async Task<PasswordResetRequest?> FindByTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        var hash = HashToken(token.Trim());
        return await context.PasswordResetRequests
            .FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
    }

    private async Task BroadcastAsync(Notification notification)
    {
        try
        {
            await caseUpdateService.NotifyNotificationCreatedAsync(
                notification.UserId, notification.Id,
                notification.Title, notification.Message,
                notification.Type, notification.EventKey,
                notification.SurfaceKey, notification.CaseId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث إشعار {NotificationId}", notification.Id);
        }
    }

    private async Task RefreshQueueAsync(CancellationToken ct)
    {
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);
    }

    private static RegistrationRequestDto ToDto(User user) => new(
        user.Id,
        user.FullName,
        user.PhoneNumber ?? string.Empty,
        user.Governorate,
        user.Village,
        user.RegistrationStatus.ToString(),
        user.RegistrationRejectedReason,
        user.IdentityStatus.ToString(),
        user.CreatedAt);

    private static string GenerateToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
