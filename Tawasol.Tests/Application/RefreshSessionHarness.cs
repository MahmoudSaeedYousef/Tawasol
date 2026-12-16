using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Identity;
using Tawasol.Infrastructure.Persistence;
using Xunit;

namespace Tawasol.Tests.Application;

// بيئة اختبار مشتركة لمسارات الجلسة: قاعدة في الذاكرة + UserManager
// متظاهر + خدمة الهوية الحقيقية، عشان الاختبارات تتعامل مع الكود
// الفعلي للتدوير والسماح وكشف إعادة الاستخدام.
internal sealed class RefreshSessionHarness : IAsyncDisposable
{
    public const string Phone = "01000000001";
    public const string Password = "OldPass1234";

    private readonly string _databaseName;

    public RefreshSessionHarness()
    {
        _databaseName = $"tawasol-session-{Guid.NewGuid()}";
        Context = NewContext();
        User = new User("محمود يوسف", Phone);
        Context.Users.Add(User);
        Context.SaveChanges();

        UserManager = BuildUserManager(User);
        Service = CreateService(Context);
    }

    public AppDbContext Context { get; }

    public User User { get; }

    public Mock<UserManager<User>> UserManager { get; }

    public IdentityService Service { get; }

    public string Role { get; set; } = "GeneralUser";

    public bool LockedOut { get; set; }

    public bool PasswordChangeSucceeds { get; set; } = true;

    // نسخة خدمة بقاعدة منفصلة على نفس قاعدة الاختبار: بتحاكي طلبين
    // متزامنين كل واحد في نطاقه الخاص.
    public IdentityService CreateService(AppDbContext context)
    {
        var manager = BuildUserManager(User);

        var signInManager = new Mock<SignInManager<User>>(
            manager.Object, Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<User>>(), null!, null!, null!, null!);
        signInManager
            .Setup(m => m.CheckPasswordSignInAsync(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync(SignInResult.Success);

        var roleManager = new Mock<RoleManager<IdentityRole<Guid>>>(
            new Mock<IRoleStore<IdentityRole<Guid>>>().Object, null!, null!, null!, null!);

        return new IdentityService(
            manager.Object, signInManager.Object, roleManager.Object,
            context, Configuration(), NullLogger<IdentityService>.Instance);
    }

    public AppDbContext NewContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(_databaseName)
            .Options);

    public Mock<UserManager<User>> BuildUserManager(User user)
    {
        var manager = new Mock<UserManager<User>>(
            new Mock<IUserStore<User>>().Object, null!, null!, null!, null!, null!, null!, null!, null!);

        manager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        manager.Setup(m => m.FindByNameAsync(Phone)).ReturnsAsync(user);
        manager.Setup(m => m.GetRolesAsync(It.IsAny<User>()))
               .ReturnsAsync(() => new List<string> { Role });
        manager.Setup(m => m.IsLockedOutAsync(It.IsAny<User>())).ReturnsAsync(() => LockedOut);
        manager.Setup(m => m.CheckPasswordAsync(It.IsAny<User>(), It.IsAny<string>()))
               .ReturnsAsync((User _, string password) => password == Password);
        manager.Setup(m => m.ChangePasswordAsync(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<string>()))
               .ReturnsAsync(() => PasswordChangeSucceeds
                   ? IdentityResult.Success
                   : IdentityResult.Failed(new IdentityError { Description = "كلمة السر ضعيفة" }));
        manager.Setup(m => m.UpdateAsync(It.IsAny<User>())).ReturnsAsync(IdentityResult.Success);
        manager.Setup(m => m.RemoveFromRolesAsync(It.IsAny<User>(), It.IsAny<IEnumerable<string>>()))
               .ReturnsAsync(IdentityResult.Success);
        manager.Setup(m => m.AddToRoleAsync(It.IsAny<User>(), It.IsAny<string>()))
               .ReturnsAsync(IdentityResult.Success);

        return manager;
    }

    public static IConfiguration Configuration() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = new string('k', 40),
            ["Jwt:Issuer"] = "TawasolAPI",
            ["Jwt:Audience"] = "TawasolFlutterApp",
            ["Auth:AccessTokenMinutes"] = "15",
            ["Auth:RefreshTokenSlidingDays"] = "30",
            ["Auth:RefreshTokenAbsoluteDays"] = "90",
            ["Auth:RefreshReuseGraceSeconds"] = "30"
        }).Build();

    // دخول ناجح وبرجّع الرمز اللي الجلسة اتبنت عليه
    public async Task<AuthResponseDto> LoginAsync(string? deviceId = "device-A")
    {
        var result = await Service.LoginAsync(Phone, Password, deviceId);
        Assert.True(result.IsSuccess, string.Join(",", result.Errors ?? new List<string>()));
        return result.Data!;
    }

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public Task<RefreshToken?> FindTokenAsync(string plaintextRefreshToken) =>
        Context.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == Hash(plaintextRefreshToken));

    public async Task<List<RefreshToken>> FamilyTokensAsync(Guid familyId) =>
        await Context.RefreshTokens.AsNoTracking()
            .Where(t => t.FamilyId == familyId)
            .OrderBy(t => t.CreatedAt)
            .ToListAsync();

    public async Task<int> LiveCountAsync(Guid familyId) =>
        await Context.RefreshTokens.AsNoTracking()
            .CountAsync(t => t.FamilyId == familyId && t.RevokedAt == null);

    // صف رمز مبني بحالة زمنية محددة (منتهي، مبطول من مدة، سلف مباشر...)
    // عشان الاختبارات تبني السيناريو بالظبط من غير أي تعديل على الكيان.
    public async Task<RefreshToken> SeedTokenAsync(
        string plaintext,
        DateTime expiresAt,
        DateTime? absoluteExpiresAt = null,
        Guid? familyId = null,
        Guid? parentTokenId = null,
        Guid? replacedByTokenId = null,
        RefreshTokenRevocationReason? revokedReason = null,
        DateTime? revokedAt = null,
        string? deviceIdHash = null)
    {
        var row = new RefreshToken(
            User.Id, Hash(plaintext), expiresAt,
            familyId ?? Guid.NewGuid(), absoluteExpiresAt ?? expiresAt,
            parentTokenId, deviceIdHash);

        if (revokedAt.HasValue)
            row.Revoke(revokedReason ?? RefreshTokenRevocationReason.Rotated, revokedAt.Value);

        if (replacedByTokenId.HasValue) row.MarkReplacedBy(replacedByTokenId.Value);

        Context.RefreshTokens.Add(row);
        await Context.SaveChangesAsync();

        return row;
    }

    public async ValueTask DisposeAsync() => await Context.DisposeAsync();
}
