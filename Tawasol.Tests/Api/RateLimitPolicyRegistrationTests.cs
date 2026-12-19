using System.Text.RegularExpressions;
using Xunit;

namespace Tawasol.Tests.Api;

// عطل 2026-12-19: مسارات استرداد كلمة السر مربوطة بسياسة
// "auth-password-reset" في AuthEndpoints، لكن السياسة ما اتسجلتش
// بـAddPolicy في Program.cs، فكل طلب استرداد كان بيقع 500
// («حدث خطأ داخلي في الخادم») قبل ما يوصل للـendpoint أصلًا،
// في الموبايل والويب معًا. الاختبار ده بيقفل الباب على أي
// سياسة مربوطة بمسار ومش مسجلة.
public class RateLimitPolicyRegistrationTests
{
    [Fact]
    public void Every_required_rate_limit_policy_is_registered()
    {
        var apiDir = FindApiDirectory();

        var required = Directory
            .GetFiles(apiDir, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(
                File.ReadAllText(file), """RequireRateLimiting\("([^"]+)"\)"""))
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .OrderBy(name => name)
            .ToList();

        var program = File.ReadAllText(Path.Combine(apiDir, "Program.cs"));
        var registered = Regex.Matches(program, """AddPolicy\("([^"]+)\"""")
            .Select(match => match.Groups[1].Value)
            .ToHashSet();

        var missing = required.Where(name => !registered.Contains(name)).ToList();

        Assert.True(
            missing.Count == 0,
            "سياسات حد معدل مربوطة بمسارات ومش مسجلة في Program.cs: "
                + string.Join(", ", missing));
    }

    private static string FindApiDirectory()
    {
        // الاختبارات بتشتغل من جوه الريبو (CI ومحليًا)، فبنطلع
        // لفوق من مكان التشغيل لحد ما نلاقي Tawasol.API/Program.cs.
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "Tawasol.API");
                if (File.Exists(Path.Combine(candidate, "Program.cs")))
                    return candidate;
                dir = dir.Parent;
            }
        }

        throw new DirectoryNotFoundException(
            "مش لاقي Tawasol.API/Program.cs فوق مكان تشغيل الاختبارات.");
    }
}
