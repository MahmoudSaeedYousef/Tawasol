using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// role=none في قايمة المستخدمين بيرجّع اللي مالهمش أي دور في AspNetUserRoles،
// عشان الحكيم يقدر يلاقي الحسابات القديمة اللي اتسجلت قبل ما الأدوار تتظبط.
public class AdminUsersRoleNoneFilterTests
{
    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tawasol-admin-{Guid.NewGuid()}")
            .Options);

    private static UserAdminService Build(AppDbContext context)
    {
        var userManager = new Mock<UserManager<User>>(
            new Mock<IUserStore<User>>().Object, null!, null!, null!, null!, null!, null!, null!, null!);

        return new UserAdminService(context, userManager.Object, Mock.Of<IIdentityService>(),
            Mock.Of<ILogger<UserAdminService>>());
    }

    [Fact]
    public async Task Only_users_without_any_role_come_back()
    {
        await using var context = NewContext();

        var withRole = new User("باحث", "01000000001");
        var withoutRole = new User("من غير دور", "01000000002");

        var role = new IdentityRole<Guid>("Researcher") { NormalizedName = "RESEARCHER" };

        context.Users.AddRange(withRole, withoutRole);
        context.Roles.Add(role);
        await context.SaveChangesAsync();

        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = withRole.Id, RoleId = role.Id });
        await context.SaveChangesAsync();

        var service = Build(context);

        var result = await service.GetUsersAsync(1, 25, null, "none", null, null, null);

        Assert.Single(result.Data!);
        Assert.Equal(withoutRole.Id, result.Data!.Single().Id);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task Without_the_filter_every_user_is_counted()
    {
        await using var context = NewContext();

        context.Users.AddRange(new User("أ", "01000000001"), new User("ب", "01000000002"));
        await context.SaveChangesAsync();

        var service = Build(context);

        var result = await service.GetUsersAsync(1, 25, null, null, null, null, null);

        Assert.Equal(2, result.TotalCount);
    }
}
