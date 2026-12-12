using Tawasol.Domain.Entities;
using Xunit;

namespace Tawasol.Tests.Domain;

// تعطيل الحساب من لوحة الحكيم: السبب ووقت التعطيل بيتحفظوا مع بعض،
// وبيتشالوا أول ما الحساب يرجع شغال. والنشاط بيتسجل عند الدخول.
public class UserSuspensionTests
{
    private static User NewUser() => new("محمود يوسف", "01000000000");

    [Fact]
    public void A_new_user_has_no_activity_and_no_suspension()
    {
        var user = NewUser();

        Assert.Null(user.LastActiveAt);
        Assert.Null(user.SuspendedAt);
        Assert.Null(user.SuspensionReason);
    }

    [Fact]
    public void Logging_in_records_the_last_activity()
    {
        var user = NewUser();
        var at = DateTime.UtcNow;

        user.MarkActive(at);

        Assert.Equal(at, user.LastActiveAt);
    }

    [Fact]
    public void Suspending_keeps_the_reason_and_the_time()
    {
        var user = NewUser();
        var at = DateTime.UtcNow;

        user.Suspend("  مخالفة شروط الاستخدام  ", at);

        Assert.False(user.IsActive);
        Assert.Equal(at, user.SuspendedAt);
        Assert.Equal("مخالفة شروط الاستخدام", user.SuspensionReason);
    }

    [Fact]
    public void Suspending_without_a_reason_is_allowed()
    {
        var user = NewUser();

        user.Suspend(null, DateTime.UtcNow);

        Assert.False(user.IsActive);
        Assert.Null(user.SuspensionReason);
        Assert.NotNull(user.SuspendedAt);
    }

    [Fact]
    public void Reactivating_clears_the_reason_and_the_suspension_time()
    {
        var user = NewUser();
        user.Suspend("مخالفة", DateTime.UtcNow);

        user.Reactivate();

        Assert.True(user.IsActive);
        Assert.Null(user.SuspendedAt);
        Assert.Null(user.SuspensionReason);
    }
}
