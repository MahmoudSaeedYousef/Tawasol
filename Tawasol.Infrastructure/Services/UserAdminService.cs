using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;

namespace Tawasol.Infrastructure.Services;

// إدارة المستخدمين من لوحة الحكيم: قائمة وبحث، تعديل البيانات، وتعطيل/تفعيل.
// مفيش حذف نهائي: التعطيل بيقفل الدخول وبيحفظ كل التاريخ المربوط بالحساب.
public class UserAdminService(
    AppDbContext context,
    UserManager<User> userManager,
    IIdentityService identityService,
    ILogger<UserAdminService> logger) : IUserAdminService
{
    private const string HakimRole = "Hakim";

    public async Task<PagedResult<UserListItemDto>> GetUsersAsync(
        int pageNumber,
        int pageSize,
        string? search,
        string? role,
        string? status,
        CancellationToken ct = default)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize is < 1 or > 100) pageSize = 25;

        IQueryable<User> query = context.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();
            query = query.Where(u =>
                u.FullName.Contains(term) ||
                (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }

        if (string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(u => u.IsActive);
        }
        else if (string.Equals(status, "inactive", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(u => !u.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            string wanted = role.Trim();
            IQueryable<Guid> inRole =
                from ur in context.UserRoles
                join r in context.Roles on ur.RoleId equals r.Id
                where r.Name == wanted
                select ur.UserId;

            query = query.Where(u => inRole.Contains(u.Id));
        }

        int total = await query.CountAsync(ct);

        var page = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.PhoneNumber,
                u.IsActive,
                u.Points,
                u.VerifiedDeliveriesCount,
                u.CreatedAt
            })
            .ToListAsync(ct);

        List<Guid> ids = page.Select(p => p.Id).ToList();

        var roleRows = await context.UserRoles
            .Where(ur => ids.Contains(ur.UserId))
            .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .ToListAsync(ct);

        Dictionary<Guid, string> roles = roleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.First().Name ?? string.Empty);

        List<UserListItemDto> items = page
            .Select(p => new UserListItemDto(
                p.Id,
                p.FullName,
                p.PhoneNumber ?? string.Empty,
                roles.TryGetValue(p.Id, out string? roleName) ? roleName : null,
                p.IsActive,
                p.Points,
                p.VerifiedDeliveriesCount,
                p.CreatedAt))
            .ToList();

        return PagedResult<UserListItemDto>.Success(items, total, pageNumber, pageSize);
    }

    public async Task<Result<bool>> UpdateUserAsync(
        Guid userId,
        string fullName,
        string phoneNumber,
        string? role,
        Guid actorId,
        CancellationToken ct = default)
    {
        User? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return Result<bool>.Failure("المستخدم غير موجود.");

        string phone = NormalizePhone(phoneNumber);
        if (phone.Length == 0) return Result<bool>.Failure("رقم الموبايل مطلوب.");

        bool phoneChanged = !string.Equals(user.PhoneNumber, phone, StringComparison.Ordinal);
        if (phoneChanged)
        {
            bool taken = await context.Users
                .AnyAsync(u => u.Id != userId && u.PhoneNumber == phone, ct);
            if (taken) return Result<bool>.Failure("الرقم ده مستخدم في حساب تاني.");
        }

        string? currentRole = await CurrentRoleAsync(userId, ct);
        bool roleChanged = !string.IsNullOrWhiteSpace(role) &&
            !string.Equals(role, currentRole, StringComparison.OrdinalIgnoreCase);

        // الحكيم ما يغيّرش دوره بنفسه، زي تغيير الدور القديم بالظبط
        if (userId == actorId && roleChanged)
            return Result<bool>.Failure("ما ينفعش تغيّر دورك بنفسك.");

        try
        {
            user.UpdateProfile(fullName, phone);
        }
        catch (Exception ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        // UserManager بيعيد حساب NormalizedUserName، ومن غيره الدخول بالرقم الجديد يفشل
        IdentityResult update = await userManager.UpdateAsync(user);
        if (!update.Succeeded)
            return Result<bool>.Failure(update.Errors.Select(e => e.Description).ToList());

        if (roleChanged)
        {
            var roleResult = await identityService.ChangeRoleAsync(userId, role!);
            if (!roleResult.IsSuccess) return roleResult;
            logger.LogWarning("تغيير دور: المستخدم {UserId} صار {Role} بواسطة {ActorId}",
                userId, role, actorId);
        }

        if (phoneChanged)
        {
            logger.LogWarning("تغيير رقم دخول: المستخدم {UserId} بواسطة {ActorId}",
                userId, actorId);
        }

        return Result<bool>.Success(true, "اتحفظت بيانات المستخدم.");
    }

    public async Task<Result<bool>> SetUserActiveAsync(
        Guid userId,
        bool isActive,
        Guid actorId,
        CancellationToken ct = default)
    {
        User? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return Result<bool>.Failure("المستخدم غير موجود.");

        if (!isActive && userId == actorId)
            return Result<bool>.Failure("ما ينفعش تعطّل حسابك انت.");

        // لازم يفضل حكيم شغال واحد على الأقل
        if (!isActive)
        {
            string? targetRole = await CurrentRoleAsync(userId, ct);
            if (string.Equals(targetRole, HakimRole, StringComparison.OrdinalIgnoreCase))
            {
                IQueryable<Guid> hakimIds =
                    from ur in context.UserRoles
                    join r in context.Roles on ur.RoleId equals r.Id
                    where r.Name == HakimRole
                    select ur.UserId;

                int otherActiveHakims = await context.Users
                    .CountAsync(u => u.IsActive && u.Id != userId && hakimIds.Contains(u.Id), ct);

                if (otherActiveHakims == 0)
                    return Result<bool>.Failure("ما ينفعش تعطّل آخر حكيم شغال في النظام.");
            }
        }

        if (isActive) user.Activate();
        else user.Deactivate();

        IdentityResult update = await userManager.UpdateAsync(user);
        if (!update.Succeeded)
            return Result<bool>.Failure(update.Errors.Select(e => e.Description).ToList());

        // التعطيل بيقطع الجلسة القائمة كمان: رموز التجديد بتتبطل، فمش هيقدر
        // يجدّد التوكن بعد ما التوكن الحالي يخلص.
        if (!isActive)
        {
            List<RefreshToken> tokens = await context.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAt == null)
                .ToListAsync(ct);

            if (tokens.Count > 0)
            {
                foreach (RefreshToken token in tokens) token.Revoke();
                await context.SaveChangesAsync(ct);
            }

            logger.LogWarning("تعطيل حساب: {UserId} بواسطة {ActorId}، واتقفل {Count} رمز تجديد",
                userId, actorId, tokens.Count);
        }
        else
        {
            logger.LogInformation("تفعيل حساب: {UserId} بواسطة {ActorId}", userId, actorId);
        }

        return Result<bool>.Success(
            true,
            isActive ? "اتفعّل الحساب." : "اتعطّل الحساب، وقفلنا جلساته، وبياناته زي ما هي.");
    }

    private async Task<string?> CurrentRoleAsync(Guid userId, CancellationToken ct)
    {
        var roles = await context.UserRoles
            .Where(ur => ur.UserId == userId)
            .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
            .ToListAsync(ct);

        return roles.FirstOrDefault();
    }

    private static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;

        string digits = new(phone.Where(char.IsDigit).ToArray());
        return digits;
    }
}
