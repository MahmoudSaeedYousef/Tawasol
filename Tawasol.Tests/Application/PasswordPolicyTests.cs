using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tawasol.Infrastructure;
using Xunit;

namespace Tawasol.Tests.Application;

// قرار محمود: كلمة السر 6 أرقام/حروف كفاية. دي سياسة Identity المركزية،
// فبتغطي التسجيل وتغيير كلمة السر وأي إعادة تعيين بتمر بـUserManager.
public class PasswordPolicyTests
{
    [Fact]
    public void Minimum_password_length_is_six_without_composition_rules()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Server=(localdb)\\test;Database=test;Trusted_Connection=True;",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();

        var password = provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password;

        Assert.Equal(6, password.RequiredLength);
        Assert.False(password.RequireDigit);
        Assert.False(password.RequireLowercase);
        Assert.False(password.RequireUppercase);
        Assert.False(password.RequireNonAlphanumeric);
    }
}
