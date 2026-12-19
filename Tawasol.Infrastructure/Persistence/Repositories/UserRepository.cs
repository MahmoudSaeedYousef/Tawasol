using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Infrastructure.Persistence.Repositories;

public class UserRepository(UserManager<User> userManager, AppDbContext context) : IUserRepository
{
    public async Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await userManager.FindByIdAsync(id.ToString());
    }
    public async Task<User?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Users
            .FromSqlInterpolated($"SELECT * FROM [AspNetUsers] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {id}")
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<User>> GetAllAsync(CancellationToken ct = default)
    {
        return await context.Users.ToListAsync(cancellationToken: ct);
    }

    public async Task<List<User>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return new List<User>();

        return await context.Users
            .Where(u => idList.Contains(u.Id))
            .ToListAsync(ct);
    }

    public async Task<User?> GetByPhoneAsync(string phone, CancellationToken ct = default)
    {
        // 🚀 استخدام FindByNameAsync أسرع وأضمن لأننا مسيفين الـ Phone جوة الـ UserName
        return await userManager.FindByNameAsync(phone);
    }

    public async Task AddAsync(User user, CancellationToken ct = default)
    {
        var result = await userManager.CreateAsync(user);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            throw new DomainException($"Failed to add user: {errors}"); // يفضل استخدام الـ DomainException بتاعك
        }
    }

    public async Task<IList<string>> GetRolesAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user == null) return Array.Empty<string>();

        return await userManager.GetRolesAsync(user);
    }

    public async Task<int> CountInRoleAsync(string role, CancellationToken ct = default)
    {
        var users = await userManager.GetUsersInRoleAsync(role);
        return users.Count;
    }

    public async Task<List<User>> GetByRoleAsync(string role, CancellationToken ct = default)
    {
        var users = await userManager.GetUsersInRoleAsync(role);
        return users.ToList();
    }

    public async Task<List<User>> GetByStatusAsync(Tawasol.Domain.Enums.UserIdentityStatus status, CancellationToken ct = default)
    {
        return await context.Users
            .Where(u => u.IdentityStatus == status)
            .ToListAsync(ct);
    }

    public async Task<List<User>> GetByRegistrationStatusAsync(
        Tawasol.Domain.Enums.UserRegistrationStatus status, CancellationToken ct = default)
    {
        return await context.Users
            .Where(u => u.RegistrationStatus == status && u.DeletedAt == null)
            .ToListAsync(ct);
    }

    public async Task<int> ClearDeviceTokenFromAllUsersAsync(
        string deviceToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(deviceToken)) return 0;
        var owners = await context.Users
            .Where(u => u.DeviceToken == deviceToken)
            .ToListAsync(ct);
        foreach (var owner in owners)
            owner.ClearDeviceToken(deviceToken);
        return owners.Count;
    }

    public async Task UpdateAsync(User user)
    {
        // 🚀 تشغيل الـ Async الحقيقي وحماية الـ Threads من الـ Block
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            throw new DomainException($"Failed to update user: {errors}");
        }
    }
}