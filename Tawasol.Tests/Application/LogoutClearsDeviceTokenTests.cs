using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Identity;
using Tawasol.Infrastructure.Persistence;
using Xunit;

namespace Tawasol.Tests.Application;

// الخروج لازم يمسح توكن إشعارات الجهاز مع إبطال رمز التجديد، وإلا الجهاز
// يفضل يستقبل إشعارات الحساب اللي خرج لحد ما حساب تاني يسجّل توكنه.
public class LogoutClearsDeviceTokenTests
{
    private const string RefreshTokenValue = "refresh-token-value";

    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tawasol-logout-{Guid.NewGuid()}")
            .Options);

    private static IConfiguration Config() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = new string('k', 40),
            ["Jwt:Issuer"] = "TawasolAPI",
            ["Jwt:Audience"] = "TawasolFlutterApp"
        }).Build();

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static async Task<(IdentityService Service, User User, RefreshToken Stored)> BuildAsync(
        AppDbContext context, string storedDeviceToken)
    {
        var user = new User("محمود يوسف", "01000000000");
        user.UpdateDeviceToken(storedDeviceToken);

        var stored = new RefreshToken(
            user.Id, Hash(RefreshTokenValue), DateTime.UtcNow.AddDays(30));
        context.RefreshTokens.Add(stored);
        await context.SaveChangesAsync();

        var userManager = new Mock<UserManager<User>>(
            new Mock<IUserStore<User>>().Object, null!, null!, null!, null!, null!, null!, null!, null!);
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString()))
                   .ReturnsAsync(user);

        var service = new IdentityService(
            userManager.Object,
            new Mock<SignInManager<User>>(userManager.Object, Mock.Of<IHttpContextAccessor>(),
                Mock.Of<IUserClaimsPrincipalFactory<User>>(), null!, null!, null!, null!).Object,
            new Mock<RoleManager<IdentityRole<Guid>>>(
                new Mock<IRoleStore<IdentityRole<Guid>>>().Object, null!, null!, null!, null!).Object,
            context,
            Config());

        return (service, user, stored);
    }

    [Fact]
    public async Task Logout_clears_the_device_token_and_revokes_the_refresh_token()
    {
        await using var context = NewContext();
        var (service, user, stored) = await BuildAsync(context, "device-token-1");

        var result = await service.LogoutAsync(user.Id, RefreshTokenValue, "device-token-1");

        Assert.True(result.IsSuccess);
        Assert.Null(user.DeviceToken);
        Assert.NotNull(stored.RevokedAt);
    }

    [Fact]
    public async Task Logout_from_another_device_keeps_the_stored_device_token()
    {
        await using var context = NewContext();
        var (service, user, stored) = await BuildAsync(context, "device-token-2");

        var result = await service.LogoutAsync(user.Id, RefreshTokenValue, "device-token-1");

        Assert.True(result.IsSuccess);
        Assert.Equal("device-token-2", user.DeviceToken);
        Assert.NotNull(stored.RevokedAt);
    }

    [Fact]
    public async Task Logout_without_a_device_token_still_clears_it()
    {
        await using var context = NewContext();
        var (service, user, _) = await BuildAsync(context, "device-token-1");

        var result = await service.LogoutAsync(user.Id, RefreshTokenValue);

        Assert.True(result.IsSuccess);
        Assert.Null(user.DeviceToken);
    }
}
