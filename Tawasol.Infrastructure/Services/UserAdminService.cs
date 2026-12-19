using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.ValueObjects;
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
        string? identityStatus,
        string? sort,
        CancellationToken ct = default)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize is < 1 or > 100) pageSize = 25;

        // شواهد قبور الحسابات المحذوفة مش مستخدمين: ما بتظهرش في قائمة
        // الحكيم ولا في بحثه، سجلاتها المالية المجهولة بس اللي بتفضل.
        IQueryable<User> query = context.Users.AsNoTracking()
            .Where(u => u.DeletedAt == null);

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
        else if (string.Equals(status, "pending-registration", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(u =>
                u.RegistrationStatus == UserRegistrationStatus.PendingApproval);
        }
        else if (string.Equals(status, "rejected-registration", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(u =>
                u.RegistrationStatus == UserRegistrationStatus.Rejected);
        }

        // فلترة بحالة الهوية: بتتدمج مع role وstatus (مثال: باحثين غير موثّقين).
        // القيمة اللي مش معروفة بتتجاهل بدل ما ترجع قايمة فاضية بالغلط.
        if (!string.IsNullOrWhiteSpace(identityStatus)
            && Enum.TryParse<UserIdentityStatus>(identityStatus.Trim(), ignoreCase: true, out UserIdentityStatus wantedIdentity))
        {
            query = query.Where(u => u.IdentityStatus == wantedIdentity);
        }

        // role=none: المستخدمين اللي مالهمش أي دور (مش موجودين في AspNetUserRoles).
        // مفيد عشان نلاقي أي حساب قديم اتسجل قبل ما الأدوار تتظبط.
        if (string.Equals(role?.Trim(), "none", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(u => !context.UserRoles.Any(ur => ur.UserId == u.Id));
        }
        else if (!string.IsNullOrWhiteSpace(role))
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

        // الترتيب على السيرفر قبل الصفحات: newest (الافتراضي) / oldest / points /
        // deliveries / name. أي قيمة تانية بترجع للأحدث.
        IQueryable<User> ordered = (sort ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "oldest" => query.OrderBy(u => u.CreatedAt),
            "points" => query.OrderByDescending(u => u.Points),
            "deliveries" => query.OrderByDescending(u => u.VerifiedDeliveriesCount),
            "name" => query.OrderBy(u => u.FullName),
            _ => query.OrderByDescending(u => u.CreatedAt)
        };

        var page = await ordered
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
                u.CreatedAt,
                u.IdentityStatus,
                u.LastActiveAt,
                u.SuspensionReason,
                u.RegistrationStatus,
                u.Village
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
                p.IdentityStatus.ToString(),
                p.LastActiveAt,
                p.SuspensionReason,
                p.IsActive,
                p.Points,
                p.VerifiedDeliveriesCount,
                p.CreatedAt,
                p.RegistrationStatus.ToString(),
                p.Village))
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
        if (user.IsDeleted) return Result<bool>.Failure("الحساب محذوف نهائياً.");
        if (user.IsDeletionPending)
            return Result<bool>.Failure("الحساب طالب حذف وموقوف لحد التنفيذ أو إلغاء صاحبه للطلب.");

        // صيغة واحدة للرقم في تعديل الحكيم زي التسجيل والدخول
        // (قرار 11)، والتعارض مع أي صيغة قديمة لحساب تاني بيترفض
        // بدل دمج حسابين بصمت.
        string phone = PhoneNumber.Normalize(phoneNumber);
        if (phone.Length == 0) return Result<bool>.Failure("رقم الموبايل مطلوب.");

        bool phoneChanged = !string.Equals(user.PhoneNumber, phone, StringComparison.Ordinal);
        if (phoneChanged)
        {
            var variants = PhoneNumber.Variants(phoneNumber);
            bool taken = await context.Users
                .AnyAsync(u => u.Id != userId
                    && (variants.Contains(u.PhoneNumber!) || variants.Contains(u.UserName!)), ct);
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

    public Task<Result<bool>> SetUserActiveAsync(
        Guid userId,
        bool isActive,
        Guid actorId,
        CancellationToken ct = default)
        => SetUserActiveCoreAsync(userId, isActive, null, actorId, ct);

    // تعطيل بسب اختياري: السبب بيتحفظ مع وقت التعطيل، وبيتشال لما الحساب يرجع شغال
    public Task<Result<bool>> SuspendUserAsync(
        Guid userId,
        string? reason,
        Guid actorId,
        CancellationToken ct = default)
        => SetUserActiveCoreAsync(userId, false, reason, actorId, ct);

    private async Task<Result<bool>> SetUserActiveCoreAsync(
        Guid userId,
        bool isActive,
        string? reason,
        Guid actorId,
        CancellationToken ct = default)
    {
        User? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return Result<bool>.Failure("المستخدم غير موجود.");
        if (user.IsDeleted) return Result<bool>.Failure("الحساب محذوف نهائياً.");
        // تفعيل/تعطيل الحكيم ما يلعبش في إيقاف طلب الحذف: صاحبه بس
        // اللي يلغيه، أو التنفيذ يجهّل الهوية في ميعاده.
        if (user.IsDeletionPending)
            return Result<bool>.Failure("الحساب طالب حذف وموقوف لحد التنفيذ أو إلغاء صاحبه للطلب.");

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

        if (isActive) user.Reactivate();
        else user.Suspend(reason, DateTime.UtcNow);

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
                DateTime revokedAt = DateTime.UtcNow;
                foreach (RefreshToken token in tokens)
                    token.Revoke(RefreshTokenRevocationReason.Suspended, revokedAt);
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
}
