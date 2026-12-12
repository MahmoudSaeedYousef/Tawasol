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

// التسجيل لازم يسيب الحساب بدور GeneralUser. الحساب اللي بيتعمل من غير دور
// بيمر من المصادقة وبيتفشل في إنشاء الحالة، وده أسوأ من رسالة خطأ.
public class RegisterDefaultRoleTests
{
    private const string DefaultRole = "GeneralUser";

    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tawasol-register-{Guid.NewGuid()}")
            .Options);

    private static IConfiguration Config() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = new string('k', 40),
            ["Jwt:Issuer"] = "TawasolAPI",
            ["Jwt:Audience"] = "TawasolFlutterApp"
        }).Build();

    private static Mock<UserManager<User>> UserManager() =>
        new(new Mock<IUserStore<User>>().Object, null!, null!, null!, null!, null!, null!, null!, null!);

    private static Mock<RoleManager<IdentityRole<Guid>>> RoleManager() =>
        new(new Mock<IRoleStore<IdentityRole<Guid>>>().Object, null!, null!, null!, null!);

    private static IdentityService Build(
        Mock<UserManager<User>> userManager,
        Mock<RoleManager<IdentityRole<Guid>>> roleManager,
        AppDbContext context) =>
        new(userManager.Object,
            new Mock<SignInManager<User>>(userManager.Object, Mock.Of<IHttpContextAccessor>(),
                Mock.Of<IUserClaimsPrincipalFactory<User>>(), null!, null!, null!, null!).Object,
            roleManager.Object,
            context,
            Config());

    [Fact]
    public async Task Registration_puts_the_new_user_in_the_general_user_role()
    {
        await using var context = NewContext();
        var userManager = UserManager();
        var roleManager = RoleManager();

        userManager.Setup(m => m.CreateAsync(It.IsAny<User>(), It.IsAny<string>()))
                   .ReturnsAsync(IdentityResult.Success);
        roleManager.Setup(r => r.RoleExistsAsync(DefaultRole)).ReturnsAsync(true);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<User>(), DefaultRole))
                   .ReturnsAsync(IdentityResult.Success);

        var service = Build(userManager, roleManager, context);

        var result = await service.RegisterAsync("محمود يوسف", "01000000000", "Pass@1234");

        Assert.True(result.IsSuccess);
        userManager.Verify(m => m.AddToRoleAsync(It.IsAny<User>(), DefaultRole), Times.Once);
    }

    [Fact]
    public async Task A_missing_default_role_is_created_before_it_is_assigned()
    {
        await using var context = NewContext();
        var userManager = UserManager();
        var roleManager = RoleManager();

        userManager.Setup(m => m.CreateAsync(It.IsAny<User>(), It.IsAny<string>()))
                   .ReturnsAsync(IdentityResult.Success);
        roleManager.Setup(r => r.RoleExistsAsync(DefaultRole)).ReturnsAsync(false);
        roleManager.Setup(r => r.CreateAsync(It.IsAny<IdentityRole<Guid>>()))
                   .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<User>(), DefaultRole))
                   .ReturnsAsync(IdentityResult.Success);

        var service = Build(userManager, roleManager, context);

        var result = await service.RegisterAsync("محمود يوسف", "01000000000", "Pass@1234");

        Assert.True(result.IsSuccess);
        roleManager.Verify(r => r.CreateAsync(It.Is<IdentityRole<Guid>>(x => x.Name == DefaultRole)), Times.Once);
        userManager.Verify(m => m.AddToRoleAsync(It.IsAny<User>(), DefaultRole), Times.Once);
    }

    [Fact]
    public async Task A_failed_role_assignment_removes_the_account_and_fails_the_registration()
    {
        await using var context = NewContext();
        var userManager = UserManager();
        var roleManager = RoleManager();

        userManager.Setup(m => m.CreateAsync(It.IsAny<User>(), It.IsAny<string>()))
                   .ReturnsAsync(IdentityResult.Success);
        roleManager.Setup(r => r.RoleExistsAsync(DefaultRole)).ReturnsAsync(true);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<User>(), DefaultRole))
                   .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "role store down" }));
        userManager.Setup(m => m.DeleteAsync(It.IsAny<User>()))
                   .ReturnsAsync(IdentityResult.Success);

        var service = Build(userManager, roleManager, context);

        var result = await service.RegisterAsync("محمود يوسف", "01000000000", "Pass@1234");

        Assert.False(result.IsSuccess);
        Assert.Contains("تعذر تجهيز الحساب", result.Message);
        // الحساب ميتسابش من غير دور
        userManager.Verify(m => m.DeleteAsync(It.IsAny<User>()), Times.Once);
    }
}
