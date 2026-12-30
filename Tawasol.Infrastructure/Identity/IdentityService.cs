using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.ValueObjects;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Identity;

public class IdentityService(
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    AppDbContext dbContext,
    IConfiguration configuration,
    ILogger<IdentityService>? logger = null)
    : IIdentityService, ISessionRevocationService
{
    // رموز التجديد الجديدة 64 بايت عشوائية (512 بت). الرموز القديمة
    // (32 بايت) بتفضل مقبولة لحد ما تنتهي طبيعياً: الطول مش بيتفحص
    // أصلاً، الهاش هو المفتاح.
    private const int RefreshTokenBytes = 64;

    // معرّف الجهاز معرّف صناعي طويل، وأي قيمة أكبر من كده بتتقص
    private const int MaxDeviceIdLength = 128;

    private static readonly string ReuseMessage = "انتهت جلستك، سجّل دخولك من جديد.";
    private static readonly string InvalidSessionMessage = "بيانات الجلسة غير صحيحة. سجّل دخولك من جديد.";
    private static readonly string ExpiredSessionMessage = "انتهت الجلسة. سجّل دخولك من جديد.";

    private readonly AuthSessionOptions _sessionOptions = AuthSessionOptions.FromConfiguration(configuration);
    private readonly ILogger _logger = logger ?? NullLogger<IdentityService>.Instance;

    // فشل الدخول بسطر واحد بسببه الحقيقي، والرقم مقنّع وكلمة السر
    // ما بتتسجلش أبداً — ده اللي بيفرّق بين «كلمة سر غلط» و«مقفول».
    private void LogLoginFailure(string phoneNumber, string reason) =>
        _logger.LogWarning("فشل دخول {Phone}: {Reason}", MaskPhone(phoneNumber), reason);

    private static string MaskPhone(string? phoneNumber)
    {
        var digits = new string((phoneNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        return digits.Length <= 5
            ? "****"
            : digits[..3] + "****" + digits[^2..];
    }

    public async Task<Result<AuthResponseDto>> RegisterAsync(
        string fullName, string phoneNumber, string password,
        string? governorate = null, string? village = null, string? deviceId = null)
    {
        // صيغة واحدة للرقم (قرار 11): 010… و+2010… نفس الحساب.
        // ولو فيه حساب قائم بأي صيغة قديمة للرقم نفسه، التسجيل
        // بيترفض بدل ما يتعمل حساب تاني أو يندمج حسابين بصمت.
        var normalizedPhone = PhoneNumber.Normalize(phoneNumber);
        if (normalizedPhone.Length == 0)
            return Result<AuthResponseDto>.Failure(
                "PHONE_REQUIRED", "رقم الموبايل مطلوب.");

        var variants = PhoneNumber.Variants(phoneNumber);
        var duplicate = await dbContext.Users.AsNoTracking().AnyAsync(
            u => variants.Contains(u.PhoneNumber!) || variants.Contains(u.UserName!));
        if (duplicate)
            return Result<AuthResponseDto>.Failure(
                "PHONE_ALREADY_REGISTERED",
                "الرقم ده مسجل بالفعل. سجّل دخولك، أو اطلب تعيين كلمة سر جديدة لو نسيتها.");

        // مستخدم واحد: بيانات الدخول والأدوار من Identity، وبيانات المشروع في نفس الصف
        var user = new User(fullName, normalizedPhone);

        // مفيش OTP (قرار 2): الحساب بيفتح طلب تسجيل مستني موافقة
        // الحكيم، ويتصفح ويتبرع كضيف بس لحد الموافقة.
        user.MarkRegistrationPending();

        // القرية إلزامية في التسجيل الجديد وبتتحفظ فعلًا (قرار 13).
        // غياب الحقل نفسه من عميل قديم لسه مقبول مؤقتًا (توافق
        // موثق في العقد) لحد ما النسخ القديمة تخرج من الخدمة.
        user.SetPlace(governorate, village);

        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            return Result<AuthResponseDto>.Failure(result.Errors.Select(e => e.Description).ToList(), "Registration failed");
        }

        // الدور لا يُقرأ من جسم الطلب: كل تسجيل جديد يبدأ GeneralUser،
        // والترقية إلى Researcher أو Hakim تتم من نقطة النهاية الإدارية فقط
        var defaultRole = nameof(UserRole.GeneralUser);

        // الدور لازم يكون موجود قبل الإضافة: لو مش موجود بنعمله. من غير الخطوة دي
        // الإضافة بتفشل في صمت، والحساب بيتعمل من غير دور (ومش يقدر يرسل حالة).
        if (!await roleManager.RoleExistsAsync(defaultRole))
            await roleManager.CreateAsync(new IdentityRole<Guid>(defaultRole));

        var roleAdded = await userManager.AddToRoleAsync(user, defaultRole);

        if (!roleAdded.Succeeded)
        {
            // حساب من غير دور أسوأ من رسالة خطأ: بنشيل الحساب اللي اتعمل
            await userManager.DeleteAsync(user);

            return Result<AuthResponseDto>.Failure(
                roleAdded.Errors.Select(e => e.Description).ToList(),
                "تعذر تجهيز الحساب. جرّب تاني، ولو المشكلة استمرت كلّم الدعم.");
        }

        // تسجيل جديد = عائلة جلسة جديدة، والحساب مستني موافقة
        // الحكيم: يقدر يتصفح ويتبرع كضيف لحد ما يوافق.
        var session = await IssueSessionAsync(user, new List<string> { defaultRole }, HashDeviceId(deviceId));
        return session.IsSuccess
            ? Result<AuthResponseDto>.Success(session.Data!,
                "اتسجل طلبك ووصل للحكيم للموافقة. لحد ما يوافق تقدر تتصفح وتتبرع كضيف.")
            : session;
    }

    public async Task<Result<AuthResponseDto>> LoginAsync(string phoneNumber, string password, string? deviceId = null)
    {
        // الدخول بأي صيغة للرقم (قرار 11): بنطبع وبندور بكل
        // الصيغ القديمة المحتملة لحد ما الصفوف تتوحد.
        var variants = PhoneNumber.Variants(phoneNumber);
        var user = variants.Count == 0
            ? null
            : await dbContext.Users.FirstOrDefaultAsync(
                u => variants.Contains(u.PhoneNumber!) || variants.Contains(u.UserName!));
        user ??= await userManager.FindByNameAsync(phoneNumber);

        if (user == null)
        {
            LogLoginFailure(phoneNumber, "رقم مش مسجل");
            return Result<AuthResponseDto>.Failure("Invalid phone number or password", "رقم الموبايل أو كلمة السر مش صح.");
        }

        // lockoutOnFailure: كل محاولة خاطئة تُحسب، وبعد 5 يُقفل الحساب 15 دقيقة (حتى لو كانت الكلمة صحيحة بعدها)
        var signIn = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (signIn.IsLockedOut)
        {
            LogLoginFailure(phoneNumber, "حساب مقفول مؤقتًا 15 دقيقة");
            return Result<AuthResponseDto>.Failure("Account is temporarily locked. Try again in 15 minutes.", "الحساب مقفول مؤقتًا بعد محاولات غلط كتير. جرّب تاني بعد 15 دقيقة.");
        }

        if (!signIn.Succeeded)
        {
            LogLoginFailure(phoneNumber, "كلمة سر غلط");
            return Result<AuthResponseDto>.Failure("Invalid phone number or password", "رقم الموبايل أو كلمة السر مش صح.");
        }

        // حساب معطّل من لوحة الحكيم ما يدخلش، حتى لو الباسورد سليم.
        // الاستثناء الوحيد: صاحب طلب حذف حساب قائم يقدر يدخل بكلمة
        // السر أثناء فترة السماح عشان يلغي الطلب، والدخول ده مقيّد
        // لمسار الحذف بس بوسيط الحماية في الـAPI، فمش استخدام عادي.
        if (!user.IsActive && !CanEnterForDeletionCancellation(user))
        {
            LogLoginFailure(phoneNumber, "حساب موقوف");
            return Result<AuthResponseDto>.Failure("ACCOUNT_SUSPENDED", "الحساب موقوف. كلّم إدارة واصل.");
        }

        // طلب التسجيل المرفوض ما بيدخلش، والسبب بيوصله هنا بدل
        // رسالة عامة. المنتظر بيدخل عادي بصلاحيات الضيف لحد
        // موافقة الحكيم (القيود مفروضة في مسارات الحالة والتعهد).
        if (user.RegistrationStatus == UserRegistrationStatus.Rejected)
        {
            var reason = string.IsNullOrWhiteSpace(user.RegistrationRejectedReason)
                ? string.Empty
                : $" السبب: {user.RegistrationRejectedReason}";
            LogLoginFailure(phoneNumber, "طلب تسجيل مرفوض");
            return Result<AuthResponseDto>.Failure(
                "REGISTRATION_REJECTED",
                "طلب تسجيلك ما اتوافقش عليه." + reason + " كلّم الحكيم لو شايف إن ده غلط.");
        }

        // آخر نشاط: بيتسجل مع كل دخول ناجح وبيظهر للحكيم في قايمة المستخدمين
        user.MarkActive(DateTime.UtcNow);
        await dbContext.SaveChangesAsync();

        var roles = await userManager.GetRolesAsync(user);

        // دخول جديد من جهاز = عائلة جلسة جديدة بسقف مطلق جديد
        return await IssueSessionAsync(user, roles.ToList(), HashDeviceId(deviceId));
    }

    public async Task<Result<AuthResponseDto>> RefreshTokenAsync(
        string? expiredToken, string refreshToken, string? deviceId = null)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return SessionFailure(SessionErrorCodes.SessionInvalid, InvalidSessionMessage);

        // الجسم القديم { expiredToken, refreshToken }: الـaccess مش شرط
        // لمعرفة صاحب الجلسة، لكن لو وصل بنتحقق بس إن صاحبه هو صاحب الرمز.
        Guid? claimedUserId = null;
        if (!string.IsNullOrWhiteSpace(expiredToken))
        {
            var principal = TryGetPrincipalFromExpiredToken(expiredToken);
            if (principal == null
                || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var claimed))
                return SessionFailure(SessionErrorCodes.SessionInvalid, InvalidSessionMessage);

            claimedUserId = claimed;
        }

        var hash = HashToken(refreshToken);

        // قفل داخلي على الرمز: الطلبات المتزامنة بنفس الرمز بتتصفّ في النسخة الواحدة
        using var lease = await RefreshTokenConcurrencyGate.AcquireAsync(hash);

        var token = await dbContext.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == hash);

        if (token == null)
        {
            _logger.LogInformation(
                "تجديد مرفوض: رمز غير معروف ({ErrorCode})", SessionErrorCodes.SessionInvalid);
            return SessionFailure(SessionErrorCodes.SessionInvalid, InvalidSessionMessage);
        }

        if (claimedUserId.HasValue && claimedUserId.Value != token.UserId)
        {
            _logger.LogInformation(
                "تجديد مرفوض: الـaccess المنتهي لصاحب تاني ({UserId} {FamilyId} {ErrorCode})",
                token.UserId, FamilyOf(token), SessionErrorCodes.SessionInvalid);
            return SessionFailure(SessionErrorCodes.SessionInvalid, InvalidSessionMessage);
        }

        var user = await userManager.FindByIdAsync(token.UserId.ToString());
        if (user == null)
            return SessionFailure(SessionErrorCodes.SessionInvalid, InvalidSessionMessage);

        // تجديد جلسة إلغاء الحذف مسموح أثناء السماح زي الدخول بالظبط
        var deletionCancellationAllowed = CanEnterForDeletionCancellation(user);

        if (user.IsDeletionPending && !deletionCancellationAllowed)
        {
            _logger.LogInformation(
                "تجديد مرفوض: طلب حذف قائم ({UserId} {FamilyId} {ErrorCode})",
                user.Id, FamilyOf(token), SessionErrorCodes.AccountDeletionPending);
            return SessionFailure(
                SessionErrorCodes.AccountDeletionPending,
                "الحساب موقوف بطلب حذف قائم. تقدر تلغي الطلب قبل ميعاد التنفيذ، أو تستنى الحذف النهائي.");
        }

        if (!user.IsActive && !deletionCancellationAllowed)
        {
            _logger.LogInformation(
                "تجديد مرفوض: حساب موقوف ({UserId} {FamilyId} {ErrorCode})",
                user.Id, FamilyOf(token), SessionErrorCodes.AccountSuspended);
            return SessionFailure(SessionErrorCodes.AccountSuspended, "الحساب موقوف. كلّم إدارة واصل.");
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            // القفل المؤقت عطل عابر، مش إلغاء جلسة: محاولات دخول فاشلة
            // (يمكن من جهاز تاني) ما تطردش صاحب التطبيق الشغال نهائياً.
            // ما بنبطلش العائلة ولا نمسح أي صف، والرد ACCOUNT_LOCKED
            // بـ429 وRetry-After لحد نهاية القفل، وبعدها نفس الرمز
            // بيجدّد عادي.
            var retryAfterSeconds = LockoutRetryAfterSeconds(user);
            _logger.LogInformation(
                "تجديد مؤجل: الحساب مقفول مؤقتاً ({UserId} {FamilyId} {ErrorCode} {RetryAfterSeconds})",
                user.Id, FamilyOf(token), SessionErrorCodes.AccountLocked, retryAfterSeconds);
            return SessionFailure(
                SessionErrorCodes.AccountLocked,
                "الحساب مقفول مؤقتاً. جرّب تاني بعد انتهاء القفل.",
                retryAfterSeconds);
        }

        var deviceIdHash = HashDeviceId(deviceId);
        var roles = (await userManager.GetRolesAsync(user)).ToList();

        // محاولتان بس: التانية للسباق النادر بين نسختين شغالة من التطبيق
        // على نفس الرمز، حيث التحديث الشرطي بيرجع صفر ونحتاج نقرأ الحالة
        // الجديدة (سماح أو إعادة استخدام).
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var step = await RotateSessionAsync(user, roles, hash, deviceIdHash, DateTime.UtcNow);
            if (!step.Retry) return step.Result!;

            dbContext.ChangeTracker.Clear();
        }

        _logger.LogWarning(
            "تجديد مرفوض: تعذر حسم السباق على الرمز ({UserId} {ErrorCode})",
            user.Id, SessionErrorCodes.SessionReuseDetected);
        return SessionFailure(SessionErrorCodes.SessionReuseDetected, ReuseMessage);
    }

    public async Task<Result<bool>> LogoutAsync(
        Guid? userId, string refreshToken, string? deviceToken = null, string? deviceId = null)
    {
        // الخروج بقى إبطال بالرمز نفسه: مش محتاج access صالح، فمفيش
        // تجديد قبل الخروج ومفيش جلسة جديدة بتفضل حية بعد «الخروج».
        // ولو الرمز ميت أو مجهول بنرد نجاح برضه (idempotent): مفيش
        // تسريب، وخروج المستخدم ما بيتعلقش أبداً.
        if (string.IsNullOrWhiteSpace(refreshToken))
            return Result<bool>.Success(true);

        var hash = HashToken(refreshToken);
        var stored = await dbContext.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == hash);

        // الرمز بتاع مستخدم تاني مش بيتلمس، ولو الطلب مصادَق (عميل
        // قديم) بنستخدم معرّف المستخدم كتحقق زيادة.
        if (stored != null && userId.HasValue && stored.UserId != userId.Value)
            return Result<bool>.Success(true);

        if (stored != null)
        {
            var family = FamilyOf(stored);
            var revoked = await RevokeSessionFamilyAsync(family, RefreshTokenRevocationReason.Logout);
            _logger.LogInformation(
                "خروج: {UserId} {FamilyId} أتبطل {Count} رمز", stored.UserId, family, revoked);
        }

        // توكن الإشعارات بيتمسح للجهاز اللي بيخرج بس: من غير كده الجهاز
        // يفضل يستقبل إشعارات الحساب اللي خرج لحد ما حساب تاني يسجّل توكنه عليه.
        var ownerId = stored?.UserId ?? userId;
        if (ownerId.HasValue)
        {
            var owner = await userManager.FindByIdAsync(ownerId.Value.ToString());
            owner?.ClearDeviceToken(deviceToken);
            await dbContext.SaveChangesAsync();
        }

        return Result<bool>.Success(true);
    }

    public async Task<Result<AuthResponseDto>> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, string refreshToken, string? deviceId = null)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user == null) return Result<AuthResponseDto>.Failure("User not found");

        // الجلسة الحالية بتتحقق الأول: كلمة سر غلط أو جلسة مش سارية
        // ما بيغيروش كلمة السر ولا بيقفلوا أي جلسة.
        var hash = HashToken(refreshToken ?? string.Empty);
        var current = await dbContext.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId);

        if (current == null || current.RevokedAt != null || current.IsExpired(DateTime.UtcNow))
        {
            _logger.LogInformation(
                "تغيير كلمة سر مرفوض: جلسة غير سارية ({UserId} {ErrorCode})",
                userId, SessionErrorCodes.SessionInvalid);
            return SessionFailure(SessionErrorCodes.SessionInvalid, InvalidSessionMessage);
        }

        if (!await userManager.CheckPasswordAsync(user, currentPassword))
            return Result<AuthResponseDto>.Failure(
                "كلمة السر الحالية غير صحيحة.", "كلمة السر الحالية غير صحيحة.");

        var changed = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!changed.Succeeded)
            return Result<AuthResponseDto>.Failure(
                changed.Errors.Select(e => e.Description).ToList(), "تعذر تغيير كلمة السر.");

        // كل العائلات التانية تتقفل، وعائلة الجهاز الحالي بتتدوّر وترجع
        // بزوج جديد، فصاحب الجهاز ما بيتطردش.
        var family = FamilyOf(current);
        var revoked = await RevokeAllUserSessionsAsync(
            userId, RefreshTokenRevocationReason.PasswordChanged, family);

        var roles = (await userManager.GetRolesAsync(user)).ToList();
        var deviceIdHash = HashDeviceId(deviceId) ?? current.DeviceIdHash;
        var now = DateTime.UtcNow;
        var absolute = current.AbsoluteExpiresAt ?? now.Add(_sessionOptions.RefreshAbsoluteLifetime);
        var newTokenId = Guid.NewGuid();

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync()
            : null;

        if (!await TryRevokeAsync(current, RefreshTokenRevocationReason.Rotated, now, newTokenId))
        {
            if (transaction != null) await transaction.RollbackAsync();
            _logger.LogWarning(
                "تغيير كلمة سر: عائلة الجلسة الحالية اتدوّرت في نفس اللحظة ({UserId} {FamilyId})",
                userId, family);
            return SessionFailure(SessionErrorCodes.SessionRevoked, ReuseMessage);
        }

        var issued = await IssueSessionAsync(
            user, roles, deviceIdHash, family, absolute, current.Id, now, newTokenId);

        if (transaction != null) await transaction.CommitAsync();

        _logger.LogInformation(
            "تغيير كلمة سر: {UserId} أتبطل {Count} جلسة تانية، وعائلة {FamilyId} اتدوّرت",
            userId, revoked, family);

        return issued;
    }

    public async Task<Result<bool>> ChangeRoleAsync(Guid userId, string role)
    {
        if (!Enum.GetNames<UserRole>().Contains(role))
            return Result<bool>.Failure($"Unknown role: {role}");

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user == null) return Result<bool>.Failure("User not found");

        var current = await userManager.GetRolesAsync(user);
        if (current.Count == 1 && current[0] == role) return Result<bool>.Success(true);

        if (current.Count > 0)
        {
            var removed = await userManager.RemoveFromRolesAsync(user, current);
            if (!removed.Succeeded)
                return Result<bool>.Failure(removed.Errors.Select(e => e.Description).ToList());
        }

        var added = await userManager.AddToRoleAsync(user, role);
        if (!added.Succeeded)
            return Result<bool>.Failure(added.Errors.Select(e => e.Description).ToList());

        // الدور القديم مش المفروض يفضل يتجدد: كل جلسات المستخدم بتتقفل
        // بسبب RoleChanged فيدخل من جديد بدوره الصحيح. الـaccess الحالي
        // بيعيش لحد 15 دقيقة كحد أقصى (نافذة موثقة ومقبولة).
        await RevokeAllUserSessionsAsync(userId, RefreshTokenRevocationReason.RoleChanged);

        return Result<bool>.Success(true);
    }

    public async Task<int> RevokeSessionFamilyAsync(
        Guid familyId, RefreshTokenRevocationReason reason, CancellationToken ct = default)
    {
        var tokens = await dbContext.RefreshTokens
            .Where(t => t.RevokedAt == null
                        && (t.FamilyId == familyId || (t.FamilyId == null && t.Id == familyId)))
            .ToListAsync(ct);

        if (tokens.Count == 0) return 0;

        var now = DateTime.UtcNow;
        foreach (var token in tokens) token.Revoke(reason, now);
        await dbContext.SaveChangesAsync(ct);

        _logger.LogInformation(
            "إبطال عائلة جلسة: {FamilyId} {Reason} {Count} رمز", familyId, reason, tokens.Count);

        return tokens.Count;
    }

    public async Task<int> RevokeAllUserSessionsAsync(
        Guid userId, RefreshTokenRevocationReason reason, Guid? exceptFamilyId = null, CancellationToken ct = default)
    {
        var query = dbContext.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null);

        if (exceptFamilyId.HasValue)
        {
            var except = exceptFamilyId.Value;
            query = query.Where(t => !(t.FamilyId == except || (t.FamilyId == null && t.Id == except)));
        }

        var tokens = await query.ToListAsync(ct);
        if (tokens.Count == 0) return 0;

        var now = DateTime.UtcNow;
        foreach (var token in tokens) token.Revoke(reason, now);
        await dbContext.SaveChangesAsync(ct);

        _logger.LogInformation(
            "إبطال جلسات مستخدم: {UserId} {Reason} {Count} رمز", userId, reason, tokens.Count);

        return tokens.Count;
    }

    // دخول مقيّد أثناء فترة سماح حذف الحساب: طلب قائم وميعاد التنفيذ
    // لسه ما جاش. بعد الميعاد أو التنفيذ مفيش دخول بأي شكل.
    private static bool CanEnterForDeletionCancellation(User user) =>
        user.IsDeletionPending
        && user.ScheduledDeletionAt.HasValue
        && DateTime.UtcNow < user.ScheduledDeletionAt.Value;

    private static Guid FamilyOf(RefreshToken token) => token.FamilyId ?? token.Id;

    private static Result<AuthResponseDto> SessionFailure(
        string code, string message, int? retryAfterSeconds = null) =>
        Result<AuthResponseDto>.Failure(code, message, retryAfterSeconds, code);

    // الثواني المتبقية على نهاية القفل المؤقت من Identity نفسه
    // (LockoutEnd)، عشان Retry-After يبقى حقيقي مش رقم ثابت.
    // لو وقت النهاية مش متاح أو عدّى (اختلاف ساعة)، بنرجع null
    // والعميل يعيد المحاولة بإيقاعه العادي من غير ما يمسح الجلسة.
    private static int? LockoutRetryAfterSeconds(User user)
    {
        if (user.LockoutEnd is not { } lockoutEnd) return null;

        var remaining = lockoutEnd - DateTimeOffset.UtcNow;
        return remaining > TimeSpan.Zero
            ? Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds))
            : null;
    }

    private sealed record RotationStep(Result<AuthResponseDto>? Result, bool Retry)
    {
        public static RotationStep Done(Result<AuthResponseDto> result) => new(result, false);
        public static RotationStep Again() => new(null, true);
    }

    // خطوة واحدة من التجديد: قراءة الحالة الحالية للرمز، وتحديد هل ده
    // تدوير عادي ولا سماح ولا إعادة استخدام، وبعدها التدوير الذري.
    private async Task<RotationStep> RotateSessionAsync(
        User user, IReadOnlyList<string> roles, string hash, string? deviceIdHash, DateTime now)
    {
        var token = await dbContext.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == hash);

        if (token == null || token.UserId != user.Id)
            return RotationStep.Done(SessionFailure(SessionErrorCodes.SessionInvalid, InvalidSessionMessage));

        var active = token;

        if (token.RevokedAt.HasValue)
        {
            var family = FamilyOf(token);

            if (token.RevokedReason == RefreshTokenRevocationReason.Rotated && token.ReplacedByTokenId.HasValue)
            {
                var successor = await dbContext.RefreshTokens.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == token.ReplacedByTokenId.Value);

                // فترة السماح: السلف المباشر للرمز النشط في نفس العائلة،
                // وخلال 30 ثانية من تدويره = سباق طلبات أو رد ضاع، مش سرقة.
                var withinGrace = now - token.RevokedAt.Value <= _sessionOptions.ReuseGrace;
                var successorIsLive = successor != null
                    && successor.RevokedAt == null
                    && !successor.IsExpired(now);

                if (withinGrace && successorIsLive)
                {
                    active = successor!;
                    _logger.LogInformation(
                        "تجديد داخل فترة السماح للسلف المباشر: {UserId} {FamilyId}", user.Id, family);
                }
                else
                {
                    await RevokeSessionFamilyAsync(family, RefreshTokenRevocationReason.ReuseDetected);
                    _logger.LogWarning(
                        "كشف إعادة استخدام رمز تجديد: {UserId} {FamilyId} {ErrorCode}",
                        user.Id, family, SessionErrorCodes.SessionReuseDetected);
                    return RotationStep.Done(SessionFailure(SessionErrorCodes.SessionReuseDetected, ReuseMessage));
                }
            }
            else
            {
                // عائلة اتقفلت لسبب غير التدوير (خروج/تعليق/كلمة سر/دور/
                // إعادة استخدام): تقديم رمز منها اشتباه، والعائلة كلها
                // بتتقفل تاني بنفس السبب من غير ما نلمس أجهزة تانية.
                await RevokeSessionFamilyAsync(family, RefreshTokenRevocationReason.ReuseDetected);
                _logger.LogWarning(
                    "كشف إعادة استخدام رمز من عائلة مقفولة ({Reason}): {UserId} {FamilyId} {ErrorCode}",
                    token.RevokedReason, user.Id, family, SessionErrorCodes.SessionReuseDetected);
                return RotationStep.Done(SessionFailure(SessionErrorCodes.SessionReuseDetected, ReuseMessage));
            }
        }

        if (active.IsExpired(now))
        {
            _logger.LogInformation(
                "تجديد مرفوض: جلسة منتهية ({UserId} {FamilyId} {ErrorCode})",
                user.Id, FamilyOf(active), SessionErrorCodes.SessionExpired);
            return RotationStep.Done(SessionFailure(SessionErrorCodes.SessionExpired, ExpiredSessionMessage));
        }

        // ربط الجهاز لين: اختلافه ما بيرفضش التجديد لوحده، بس بيتسجل
        if (deviceIdHash != null && active.DeviceIdHash != null
            && !string.Equals(deviceIdHash, active.DeviceIdHash, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "تجديد من جهاز مختلف عن صاحب الجلسة: {UserId} {FamilyId}", user.Id, FamilyOf(active));
        }

        var familyId = FamilyOf(active);
        var absolute = active.AbsoluteExpiresAt ?? now.Add(_sessionOptions.RefreshAbsoluteLifetime);
        var newTokenId = Guid.NewGuid();

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync()
            : null;

        // التدوير الذري: القديم يتقفل بسبب Rotated ويشاور على الجديد في
        // نفس التحديث الشرطي (RevokedAt IS NULL)، فطلبين متزامنين بنفس
        // الرمز ما بينجحوش مع بعض أبداً.
        if (!await TryRevokeAsync(active, RefreshTokenRevocationReason.Rotated, now, newTokenId))
        {
            if (transaction != null) await transaction.RollbackAsync();
            return RotationStep.Again();
        }

        var issued = await IssueSessionAsync(
            user, roles, deviceIdHash ?? active.DeviceIdHash, familyId, absolute, active.Id, now, newTokenId);

        if (transaction != null) await transaction.CommitAsync();

        // تجديد التوكن نشاط كمان: المستخدم فاتح التطبيق وبيستخدمه
        user.MarkActive(DateTime.UtcNow);
        await dbContext.SaveChangesAsync();

        _logger.LogInformation(
            "تجديد ناجح: {UserId} {FamilyId} {RotatedTokenId}", user.Id, familyId, active.Id);

        return RotationStep.Done(issued);
    }

    // تحديث شرطي (compare-and-swap) على RevokedAt IS NULL. على SQL Server
    // ده بيضمن إن نسختين من التطبيق ما يصدروش جلستين من نفس الرمز. مزود
    // الاختبار في الذاكرة مش بيدعم التحديث الشرطي، والقفل الداخلي اللي
    // فوق بيضمن الترتيب في النسخة الواحدة، فبنستخدم المسار المتتبَّع.
    private async Task<bool> TryRevokeAsync(
        RefreshToken token, RefreshTokenRevocationReason reason, DateTime now, Guid? replacedByTokenId = null)
    {
        if (dbContext.Database.IsRelational())
        {
            var affected = await dbContext.RefreshTokens
                .Where(t => t.Id == token.Id && t.RevokedAt == null)
                .ExecuteUpdateAsync(setters =>
                {
                    setters.SetProperty(t => t.RevokedAt, (DateTime?)now);
                    setters.SetProperty(t => t.RevokedReason, (RefreshTokenRevocationReason?)reason);
                    if (replacedByTokenId.HasValue)
                        setters.SetProperty(t => t.ReplacedByTokenId, replacedByTokenId.Value);
                });

            return affected > 0;
        }

        var tracked = await dbContext.RefreshTokens.FirstOrDefaultAsync(t => t.Id == token.Id);
        if (tracked == null || tracked.RevokedAt != null) return false;

        tracked.Revoke(reason, now);
        if (replacedByTokenId.HasValue) tracked.MarkReplacedBy(replacedByTokenId.Value);

        return true;
    }

    // إصدار زوج توكنات لصف رمز جديد في العائلة. familyId فاضي = عائلة
    // جديدة (دخول/تسجيل)، ومش فاضي = تدوير داخل نفس العائلة.
    private async Task<Result<AuthResponseDto>> IssueSessionAsync(
        User user,
        IReadOnlyList<string> roles,
        string? deviceIdHash,
        Guid? familyId = null,
        DateTime? absoluteExpiresAt = null,
        Guid? parentTokenId = null,
        DateTime? lastUsedAt = null,
        Guid? tokenId = null)
    {
        var now = DateTime.UtcNow;
        var family = familyId ?? Guid.NewGuid();
        var absolute = absoluteExpiresAt ?? now.Add(_sessionOptions.RefreshAbsoluteLifetime);

        var slidingExpiry = now.Add(_sessionOptions.RefreshSlidingLifetime);
        var expiresAt = slidingExpiry < absolute ? slidingExpiry : absolute;

        var refreshToken = GenerateRefreshToken();

        // يُحفظ تجزئة الرمز فقط، وأي إبطال معلّق في نفس الحفظ
        dbContext.RefreshTokens.Add(new RefreshToken(
            user.Id, HashToken(refreshToken), expiresAt, family, absolute,
            parentTokenId, deviceIdHash, lastUsedAt, tokenId));

        await dbContext.SaveChangesAsync();

        var accessExpiresAt = now.Add(_sessionOptions.AccessTokenLifetime);
        var accessToken = GenerateJwtToken(user, roles, family, accessExpiresAt);

        return Result<AuthResponseDto>.Success(new AuthResponseDto(
            user.Id.ToString(),
            accessToken,
            refreshToken,
            user.FullName,
            user.PhoneNumber!,
            roles.FirstOrDefault() ?? "GeneralUser",
            user.Points,
            user.GetTitle(), // Use the domain method to get the title
            ErrorLogsAccessPolicy.IsAllowed(user.PhoneNumber, roles.Contains("Hakim"), configuration),
            accessExpiresAt,
            expiresAt,
            user.RegistrationStatus.ToString(),
            user.RegistrationRejectedReason,
            user.Village,
            user.Governorate));
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    // معرّف الجهاز بيتحفظ هاشاً لا نصاً. أي معرّف مش صالح بيتجاهل.
    private static string? HashDeviceId(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;

        var trimmed = deviceId.Trim();
        if (trimmed.Length > MaxDeviceIdLength) trimmed = trimmed[..MaxDeviceIdLength];

        return HashToken(trimmed);
    }

    private string GenerateJwtToken(
        User user, IEnumerable<string> roles, Guid sessionFamilyId, DateTime expiresAt)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName!),
            new("FullName", user.FullName),
            // معرّف الجلسة (العائلة) في التوكن: تتبع في اللوجات وربط
            // اتصال SignalR بجلسته. إضافة لا تكسر عميلاً قديماً.
            new("sid", sessionFamilyId.ToString())
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Secret"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: configuration["Jwt:Issuer"],
            audience: configuration["Jwt:Audience"],
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string GenerateRefreshToken()
    {
        var randomNumber = new byte[RefreshTokenBytes];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomNumber);
        return Convert.ToBase64String(randomNumber);
    }

    // التحقق من التوكن المنتهي: التوقيع والمُصدر والجمهور، من غير فحص
    // الصلاحية الزمنية (ده توكن منتهي بطبيعته).
    private ClaimsPrincipal? TryGetPrincipalFromExpiredToken(string token)
    {
        var tokenValidationParameters = new TokenValidationParameters
        {
            ValidateAudience = true,
            ValidAudience = configuration["Jwt:Audience"],
            ValidateIssuer = true,
            ValidIssuer = configuration["Jwt:Issuer"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Secret"]!)),
            ValidateLifetime = false
        };

        try
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);

            if (securityToken is not JwtSecurityToken jwtSecurityToken
                || !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase))
                return null;

            return principal;
        }
        catch
        {
            return null;
        }
    }
}
