using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Identity;

public class IdentityService(
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    AppDbContext dbContext,
    IConfiguration configuration)
    : IIdentityService
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    public async Task<Result<AuthResponseDto>> RegisterAsync(
        string fullName, string phoneNumber, string password,
        string? governorate = null, string? village = null)
    {
        // مستخدم واحد: بيانات الدخول والأدوار من Identity، وبيانات المشروع في نفس الصف
        var user = new User(fullName, phoneNumber);

        // مكان المستخدم اختياري: بيتحفظ بس لو اتبعت، والتسجيل القديم زي ما هو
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

        return await GenerateAuthResponse(user, new List<string> { defaultRole });
    }

    public async Task<Result<AuthResponseDto>> LoginAsync(string phoneNumber, string password)
    {
        var user = await userManager.FindByNameAsync(phoneNumber);

        if (user == null)
        {
            return Result<AuthResponseDto>.Failure("Invalid phone number or password");
        }

        // lockoutOnFailure: كل محاولة خاطئة تُحسب، وبعد 5 يُقفل الحساب 15 دقيقة (حتى لو كانت الكلمة صحيحة بعدها)
        var signIn = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (signIn.IsLockedOut)
        {
            return Result<AuthResponseDto>.Failure("Account is temporarily locked. Try again in 15 minutes.");
        }

        if (!signIn.Succeeded)
        {
            return Result<AuthResponseDto>.Failure("Invalid phone number or password");
        }

        // حساب معطّل من لوحة الحكيم ما يدخلش، حتى لو الباسورد سليم.
        // الاستثناء الوحيد: صاحب طلب حذف حساب قائم يقدر يدخل بكلمة
        // السر أثناء فترة السماح عشان يلغي الطلب، والدخول ده مقيّد
        // لمسار الحذف بس بوسيط الحماية في الـAPI، فمش استخدام عادي.
        if (!user.IsActive && !CanEnterForDeletionCancellation(user))
        {
            return Result<AuthResponseDto>.Failure("الحساب موقوف. كلّم إدارة واصل.");
        }

        // آخر نشاط: بيتسجل مع كل دخول ناجح وبيظهر للحكيم في قايمة المستخدمين
        user.MarkActive(DateTime.UtcNow);
        await dbContext.SaveChangesAsync();

        var roles = await userManager.GetRolesAsync(user);
        return await GenerateAuthResponse(user, roles);
    }

    public async Task<Result<AuthResponseDto>> RefreshTokenAsync(string expiredToken, string refreshToken)
    {
        ClaimsPrincipal? principal;
        try
        {
            principal = GetPrincipalFromExpiredToken(expiredToken);
        }
        catch
        {
            principal = null;
        }

        if (principal == null) return Result<AuthResponseDto>.Failure("Invalid token");

        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Result<AuthResponseDto>.Failure("Invalid token");

        var hash = HashToken(refreshToken);
        var stored = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(t => t.UserId == userId && t.TokenHash == hash);

        if (stored == null)
            return Result<AuthResponseDto>.Failure("Invalid refresh token");

        // رمز مُبطل أو منتهٍ: لو كان مُبطلاً فهذا إعادة استخدام مشبوهة، فنُبطل كل رموز المستخدم
        if (!stored.IsActive)
        {
            if (stored.RevokedAt != null)
            {
                var active = await dbContext.RefreshTokens
                    .Where(t => t.UserId == userId && t.RevokedAt == null)
                    .ToListAsync();
                foreach (var t in active) t.Revoke();
                await dbContext.SaveChangesAsync();
            }

            return Result<AuthResponseDto>.Failure("Invalid refresh token");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        // تجديد جلسة إلغاء الحذف مسموح أثناء السماح زي الدخول بالظبط،
        // والوسيط بيقيّد التوكن الجديد لمسار الحذف بس.
        if (user == null
            || (!user.IsActive && !CanEnterForDeletionCancellation(user))
            || await userManager.IsLockedOutAsync(user))
            return Result<AuthResponseDto>.Failure("Invalid refresh token");

        // تجديد التوكن نشاط كمان: المستخدم فاتح التطبيق وبيستخدمه
        user.MarkActive(DateTime.UtcNow);

        // تدوير: الرمز القديم يُبطل ويصدر رمز جديد (GenerateAuthResponse يحفظ الجديد ويحفظ هذا الإبطال معه)
        stored.Revoke();

        var roles = await userManager.GetRolesAsync(user);
        return await GenerateAuthResponse(user, roles);
    }

    public async Task<Result<bool>> LogoutAsync(Guid userId, string refreshToken, string? deviceToken = null)
    {
        var hash = HashToken(refreshToken);
        var stored = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(t => t.UserId == userId && t.TokenHash == hash);

        stored?.Revoke();

        // توكن الإشعارات بيتمسح في نفس الحفظ: من غير كده الجهاز يفضل يستقبل
        // إشعارات الحساب اللي خرج لحد ما حساب تاني يسجّل توكنه عليه.
        var user = await userManager.FindByIdAsync(userId.ToString());
        user?.ClearDeviceToken(deviceToken);

        await dbContext.SaveChangesAsync();

        return Result<bool>.Success(true);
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

        return Result<bool>.Success(true);
    }

    // دخول مقيّد أثناء فترة سماح حذف الحساب: طلب قائم وميعاد التنفيذ
    // لسه ما جاش. بعد الميعاد أو التنفيذ مفيش دخول بأي شكل.
    private static bool CanEnterForDeletionCancellation(User user) =>
        user.IsDeletionPending
        && user.ScheduledDeletionAt.HasValue
        && DateTime.UtcNow < user.ScheduledDeletionAt.Value;

    private async Task<Result<AuthResponseDto>> GenerateAuthResponse(User user, IEnumerable<string> roles)
    {
        var token = GenerateJwtToken(user, roles);
        var refreshToken = GenerateRefreshToken();

        // يُحفظ تجزئة الرمز فقط، وأي إبطال معلّق في نفس الحفظ
        dbContext.RefreshTokens.Add(new RefreshToken(user.Id, HashToken(refreshToken), DateTime.UtcNow.Add(RefreshTokenLifetime)));
        await dbContext.SaveChangesAsync();

        return Result<AuthResponseDto>.Success(new AuthResponseDto(
            user.Id.ToString(),
            token,
            refreshToken,
            user.FullName,
            user.PhoneNumber!,
            roles.FirstOrDefault() ?? "GeneralUser",
            user.Points,
            user.GetTitle(), // Use the domain method to get the title
            ErrorLogsAccessPolicy.IsAllowed(user.PhoneNumber, roles.Contains("Hakim"), configuration)
        ));
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private string GenerateJwtToken(User user, IEnumerable<string> roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName!),
            new("FullName", user.FullName)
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
            expires: DateTime.UtcNow.AddMinutes(15), // Short-lived access token
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string GenerateRefreshToken()
    {
        var randomNumber = new byte[32];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomNumber);
        return Convert.ToBase64String(randomNumber);
    }

    private ClaimsPrincipal? GetPrincipalFromExpiredToken(string token)
    {
        var tokenValidationParameters = new TokenValidationParameters
        {
            ValidateAudience = false,
            ValidateIssuer = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Secret"]!)),
            ValidateLifetime = false
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);

        if (securityToken is not JwtSecurityToken jwtSecurityToken || !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase))
            return null;

        return principal;
    }
}
