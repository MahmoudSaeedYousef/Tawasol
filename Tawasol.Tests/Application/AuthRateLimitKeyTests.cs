using Tawasol.Application.Common.Security;
using Xunit;

namespace Tawasol.Tests.Application;

// حد الدخول لازم يتقسم حسب العميل: مستخدمين ورا نفس عنوان الشبكة
// ما يشاركوش عدّاد واحد، والمحاولات على نفس الرقم من نفس العنوان تتعدّ.
public class AuthRateLimitKeyTests
{
    [Fact]
    public void Different_phones_behind_the_same_ip_get_different_keys()
    {
        var first = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000001");
        var second = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000002");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Same_phone_and_ip_get_the_same_key()
    {
        var first = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000001");
        var second = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000001");

        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData("+201000000001")]
    [InlineData("00201000000001")]
    [InlineData("0100 000 0001")]
    [InlineData("0100-000-0001")]
    public void Phone_formats_normalize_to_the_same_key(string variant)
    {
        var local = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000001");
        var other = AuthRateLimitKey.ForPhone("203.0.113.10", variant);

        Assert.Equal(local, other);
    }

    [Fact]
    public void Same_phone_from_a_different_ip_gets_a_different_key()
    {
        var first = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000001");
        var second = AuthRateLimitKey.ForPhone("203.0.113.11", "01000000001");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Key_never_contains_the_raw_phone_number()
    {
        var key = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000001");

        Assert.DoesNotContain("01000000001", key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("مش رقم")]
    public void Missing_phone_falls_back_to_the_ip_key(string? phone)
    {
        var key = AuthRateLimitKey.ForPhone("203.0.113.10", phone);

        Assert.Equal(AuthRateLimitKey.ForIp("203.0.113.10"), key);
    }

    [Fact]
    public void Phone_hash_key_matches_the_phone_key()
    {
        var normalized = AuthRateLimitKey.NormalizePhone("+201000000001");
        var viaHash = AuthRateLimitKey.ForPhoneHash(
            "203.0.113.10", AuthRateLimitKey.Hash(normalized!));
        var direct = AuthRateLimitKey.ForPhone("203.0.113.10", "01000000001");

        Assert.Equal(direct, viaHash);
    }

    [Fact]
    public void Different_refresh_tokens_behind_the_same_ip_get_different_keys()
    {
        var first = AuthRateLimitKey.ForRefreshTokenHash(
            "203.0.113.10", AuthRateLimitKey.Hash("refresh-token-a"));
        var second = AuthRateLimitKey.ForRefreshTokenHash(
            "203.0.113.10", AuthRateLimitKey.Hash("refresh-token-b"));

        Assert.NotEqual(first, second);
        Assert.DoesNotContain("refresh-token-a", first);
    }

    [Fact]
    public void Different_users_behind_the_same_ip_get_different_keys()
    {
        var first = AuthRateLimitKey.ForUser("203.0.113.10", "user-1");
        var second = AuthRateLimitKey.ForUser("203.0.113.10", "user-2");

        Assert.NotEqual(first, second);
    }

    // التجديد والخروج بيتقاسوا لكل جلسة على حدة (عنوان + هاش الرمز):
    // مستخدم شرعي عنده جلسة مشغولة ما بياخدش 429 على جلسة تانية،
    // وإعادة المحاولة بنفس الرمز بتقع على نفس العدّاد مش عدّاد جديد.
    [Fact]
    public void The_same_refresh_token_always_lands_on_the_same_partition()
    {
        var hash = AuthRateLimitKey.Hash("refresh-token-a");

        Assert.Equal(
            AuthRateLimitKey.ForRefreshTokenHash("203.0.113.10", hash),
            AuthRateLimitKey.ForRefreshTokenHash("203.0.113.10", hash));
    }

    [Fact]
    public void A_missing_token_hash_falls_back_to_the_ip_partition()
    {
        Assert.Equal(
            AuthRateLimitKey.ForIp("203.0.113.10"),
            AuthRateLimitKey.ForRefreshTokenHash("203.0.113.10", null));
    }

    [Fact]
    public void Missing_ip_still_produces_a_stable_key()
    {
        Assert.Equal(
            AuthRateLimitKey.ForPhone(null, "01000000001"),
            AuthRateLimitKey.ForPhone(null, "01000000001"));
    }
}
