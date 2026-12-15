using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Features.Notifications.Templates;
using Xunit;

namespace Tawasol.Tests.Application;

// قواعد الـpush المجمّع لطوابير المراجعة: حد طابور أو وقت، سقف يومي،
// هدوء 00:00-08:00 بتوقيت القاهرة، وصيغة عددية من غير أسماء أو مبالغ.
public class ReviewQueuePushPolicyTests
{
    // 15 ديسمبر: القاهرة UTC+2، فـ10:00 UTC هي 12:00 ظهرًا في القاهرة
    private static readonly DateTime NoonCairoUtc = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private static ReviewQueueSnapshot Snapshot(int total, DateTime? oldest = null) =>
        new(new[] { (NotificationTemplates.QueueFinancialDonations, total) }, oldest);

    [Fact]
    public void Small_fresh_queue_does_not_push()
    {
        Assert.False(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(2, NoonCairoUtc.AddMinutes(-30)), NoonCairoUtc, null, 0, 0));
    }

    [Fact]
    public void Queue_at_threshold_pushes_once_aggregated()
    {
        Assert.True(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(ReviewQueuePushPolicy.QueueThreshold, NoonCairoUtc), NoonCairoUtc, null, 0, 0));
    }

    [Fact]
    public void Old_item_pushes_even_when_queue_is_small()
    {
        Assert.True(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(1, NoonCairoUtc.AddHours(-5)), NoonCairoUtc, null, 0, 0));
    }

    [Fact]
    public void Quiet_hours_in_cairo_block_the_push()
    {
        // 23:00 UTC = 01:00 بعد نص الليل في القاهرة
        var nightUtc = new DateTime(2026, 12, 15, 23, 0, 0, DateTimeKind.Utc);
        Assert.True(ReviewQueuePushPolicy.IsQuietHours(nightUtc));
        Assert.False(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(9, nightUtc.AddHours(-9)), nightUtc, null, 0, 0));

        // 06:00 UTC = 08:00 الصبح في القاهرة: الهدوء خلص
        var morningUtc = new DateTime(2026, 12, 16, 6, 0, 0, DateTimeKind.Utc);
        Assert.False(ReviewQueuePushPolicy.IsQuietHours(morningUtc));
        Assert.True(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(9, morningUtc.AddHours(-9)), morningUtc, null, 0, 0));
    }

    [Fact]
    public void Daily_cap_blocks_the_push()
    {
        Assert.False(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(9, NoonCairoUtc.AddHours(-9)), NoonCairoUtc, null, 0,
            ReviewQueuePushPolicy.DailyPushCap));
    }

    [Fact]
    public void Cooldown_blocks_repeat_until_queue_surges()
    {
        var lastPush = NoonCairoUtc.AddHours(-1);
        Assert.False(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(6, NoonCairoUtc.AddHours(-6)), NoonCairoUtc, lastPush, 5, 1));
        Assert.True(ReviewQueuePushPolicy.ShouldPush(
            Snapshot(10, NoonCairoUtc.AddHours(-6)), NoonCairoUtc, lastPush, 5, 1));
    }

    [Fact]
    public void Empty_queue_never_pushes()
    {
        Assert.False(ReviewQueuePushPolicy.ShouldPush(
            ReviewQueueSnapshot.Empty, NoonCairoUtc, null, 0, 0));
    }

    [Fact]
    public void Message_is_numeric_without_names_or_amounts()
    {
        var snapshot = new ReviewQueueSnapshot(new[]
        {
            (NotificationTemplates.QueueFinancialDonations, 5),
            (NotificationTemplates.QueueIdentities, 2),
            (NotificationTemplates.QueueNewCases, 0),
        }, null);

        var message = snapshot.ToNumericMessage();

        Assert.Contains("5 تبرعات مالية بانتظار المراجعة", message);
        Assert.Contains("2 هويات بانتظار المراجعة", message);
        Assert.DoesNotContain("حالات جديدة", message);
    }
}
