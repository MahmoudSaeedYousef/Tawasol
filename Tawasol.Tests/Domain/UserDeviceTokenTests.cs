using Tawasol.Domain.Entities;
using Xunit;

namespace Tawasol.Tests.Domain;

// توكن إشعارات الجهاز بيتمسح عند الخروج عشان الجهاز ما يستقبلش إشعارات
// الحساب اللي صاحبه خرج منه. الخروج من جهاز ما يسكّتش جهاز تاني سجّل بعده.
public class UserDeviceTokenTests
{
    private static User NewUserWithToken(string token)
    {
        var user = new User("محمود يوسف", "01000000000");
        user.UpdateDeviceToken(token);
        return user;
    }

    [Fact]
    public void Clearing_with_the_same_device_token_removes_it()
    {
        var user = NewUserWithToken("device-token-1");

        var cleared = user.ClearDeviceToken("device-token-1");

        Assert.True(cleared);
        Assert.Null(user.DeviceToken);
    }

    [Fact]
    public void Clearing_from_another_device_keeps_the_stored_token()
    {
        var user = NewUserWithToken("device-token-2");

        var cleared = user.ClearDeviceToken("device-token-1");

        Assert.False(cleared);
        Assert.Equal("device-token-2", user.DeviceToken);
    }

    [Fact]
    public void Clearing_without_a_device_token_removes_it()
    {
        var user = NewUserWithToken("device-token-1");

        var cleared = user.ClearDeviceToken();

        Assert.True(cleared);
        Assert.Null(user.DeviceToken);
    }

    [Fact]
    public void Clearing_when_there_is_no_token_is_a_no_op()
    {
        var user = new User("محمود يوسف", "01000000000");

        Assert.False(user.ClearDeviceToken("device-token-1"));
        Assert.Null(user.DeviceToken);
    }
}
