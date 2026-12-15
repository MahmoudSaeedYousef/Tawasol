using Tawasol.Application.Common.Security;
using Xunit;

namespace Tawasol.Tests.Application;

// حد تبرع الضيف بالساعة (٥/ساعة) متقسم بالعنوان والجهاز مع بعض:
// أجهزة مختلفة ورا نفس عنوان الشبكة ما بتشاركش عدّاد واحد، ونفس
// الجهاز من نفس العنوان بيتحسب على نفس العدّاد. ووقت الانتظار
// (Retry-After) حقيقي في الحدين: احتياطي الساعة للحد بالساعة،
// وخروج أقدم سجل من نافذة الـ٢٤ ساعة للسقف اليومي.
public class GuestDonationRateLimitTests
{
    [Fact]
    public void Different_devices_behind_the_same_ip_get_different_keys()
    {
        var first = GuestDonationRateLimit.PartitionKey("203.0.113.10", "device-a");
        var second = GuestDonationRateLimit.PartitionKey("203.0.113.10", "device-b");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Same_device_and_ip_get_the_same_key()
    {
        var first = GuestDonationRateLimit.PartitionKey("203.0.113.10", "device-a");
        var second = GuestDonationRateLimit.PartitionKey("203.0.113.10", " device-a ");

        Assert.Equal(first, second);
    }

    [Fact]
    public void Same_device_from_a_different_ip_gets_a_different_key()
    {
        var first = GuestDonationRateLimit.PartitionKey("203.0.113.10", "device-a");
        var second = GuestDonationRateLimit.PartitionKey("203.0.113.11", "device-a");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Key_never_contains_the_raw_device_id_and_stays_bounded()
    {
        var key = GuestDonationRateLimit.PartitionKey(
            "203.0.113.10", new string('x', 10_000));

        Assert.DoesNotContain(new string('x', 100), key);
        Assert.True(key.Length < 128);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_device_shares_one_unknown_partition_per_ip(string? deviceId)
    {
        var key = GuestDonationRateLimit.PartitionKey("203.0.113.10", deviceId);

        // من غير هيدر مفيش تجاوز: نفس العنوان من غير جهاز عدّاد واحد،
        // ومنفصل عن أي جهاز حقيقي من نفس العنوان.
        Assert.Equal(
            GuestDonationRateLimit.PartitionKey("203.0.113.10", null), key);
        Assert.NotEqual(
            GuestDonationRateLimit.PartitionKey("203.0.113.10", "device-a"), key);
        Assert.NotEqual(
            GuestDonationRateLimit.PartitionKey("203.0.113.11", null), key);
    }

    [Fact]
    public void Guest_path_fallback_wait_is_the_hour_window()
    {
        // نافذة تبرع الضيف ساعة (3600) والنافذة العامة دقيقة (60):
        // الاحتياطي لمسار الضيف لازم يبقى الساعة مش الدقيقة.
        Assert.Equal(3600, GuestDonationRateLimit.FallbackRetryAfterSeconds(
            "/api/donations/guest", guestDonationWindowSeconds: 3600, defaultWindowSeconds: 60));
        Assert.Equal(3600, GuestDonationRateLimit.FallbackRetryAfterSeconds(
            "/API/DONATIONS/GUEST", guestDonationWindowSeconds: 3600, defaultWindowSeconds: 60));
        Assert.Equal(60, GuestDonationRateLimit.FallbackRetryAfterSeconds(
            "/api/cases", guestDonationWindowSeconds: 3600, defaultWindowSeconds: 60));
    }

    [Fact]
    public void Daily_retry_after_runs_until_the_oldest_record_leaves_the_window()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        // أقدم سجل محسوب من ٢٣ ساعة: فاضل ساعة واحدة على خروجه.
        var oldest = now.AddHours(-23);

        Assert.Equal(3600, GuestDonationRateLimit.DailyRetryAfterSeconds(oldest, now));
    }

    [Fact]
    public void Daily_retry_after_is_sane_at_the_edges()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

        // سجل لسه طازج: الانتظار النافذة كلها تقريباً، ومش أكتر منها.
        Assert.Equal(24 * 3600,
            GuestDonationRateLimit.DailyRetryAfterSeconds(now, now));
        // سجل على حافة الخروج: ثانية واحدة على الأقل، مش صفر أو سالب.
        Assert.Equal(1,
            GuestDonationRateLimit.DailyRetryAfterSeconds(now.AddHours(-24).AddSeconds(-5), now));
        // مفيش سجل متاح: النافذة كلها، أأمن من رقم صغير.
        Assert.Equal(24 * 3600,
            GuestDonationRateLimit.DailyRetryAfterSeconds(null, now));
    }
}
