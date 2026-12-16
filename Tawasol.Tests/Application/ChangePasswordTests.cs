using Tawasol.Application.DTOs.Auth;
using Tawasol.Domain.Entities;
using Xunit;

namespace Tawasol.Tests.Application;

// تغيير كلمة السر: الكلمة الحالية الغلط بترفض ولا بتقفل أي جلسة،
// والصح بتقفل كل العائلات التانية وتدوّر عائلة الجهاز الحالي فترجع
// بزوج جديد من غير ما صاحب الجهاز يتطرد.
public class ChangePasswordTests
{
    [Fact]
    public async Task A_wrong_current_password_is_rejected_and_revokes_nothing()
    {
        await using var h = new RefreshSessionHarness();
        var deviceA = await h.LoginAsync("device-A");
        var deviceB = await h.LoginAsync("device-B");

        var result = await h.Service.ChangePasswordAsync(
            h.User.Id, "wrong-password", "NewPass1234", deviceA.RefreshToken, "device-A");

        Assert.False(result.IsSuccess);
        Assert.Contains("كلمة السر الحالية", result.Message);

        var familyA = (await h.FindTokenAsync(deviceA.RefreshToken))!.FamilyId!.Value;
        var familyB = (await h.FindTokenAsync(deviceB.RefreshToken))!.FamilyId!.Value;

        Assert.Equal(1, await h.LiveCountAsync(familyA));
        Assert.Equal(1, await h.LiveCountAsync(familyB));
        Assert.Null((await h.FindTokenAsync(deviceA.RefreshToken))!.RevokedAt);
    }

    [Fact]
    public async Task A_rejected_new_password_revokes_nothing()
    {
        await using var h = new RefreshSessionHarness();
        var deviceA = await h.LoginAsync("device-A");
        var deviceB = await h.LoginAsync("device-B");
        h.PasswordChangeSucceeds = false;

        var result = await h.Service.ChangePasswordAsync(
            h.User.Id, RefreshSessionHarness.Password, "weak", deviceA.RefreshToken, "device-A");

        Assert.False(result.IsSuccess);

        var familyB = (await h.FindTokenAsync(deviceB.RefreshToken))!.FamilyId!.Value;
        Assert.Equal(1, await h.LiveCountAsync(familyB));
    }

    [Fact]
    public async Task A_successful_change_closes_the_other_families_and_rotates_the_current_one()
    {
        await using var h = new RefreshSessionHarness();
        var deviceA = await h.LoginAsync("device-A");
        var deviceB = await h.LoginAsync("device-B");

        var familyA = (await h.FindTokenAsync(deviceA.RefreshToken))!.FamilyId!.Value;
        var familyB = (await h.FindTokenAsync(deviceB.RefreshToken))!.FamilyId!.Value;

        var result = await h.Service.ChangePasswordAsync(
            h.User.Id, RefreshSessionHarness.Password, "NewPass1234", deviceA.RefreshToken, "device-A");

        Assert.True(result.IsSuccess);
        Assert.NotEqual(deviceA.RefreshToken, result.Data!.RefreshToken);

        // الجهاز التاني اتقفل بسبب PasswordChanged
        var rowsB = await h.FamilyTokensAsync(familyB);
        Assert.All(rowsB, t => Assert.Equal(RefreshTokenRevocationReason.PasswordChanged, t.RevokedReason));

        // الجهاز الحالي: نفس العائلة، الصف القديم Rotated، والجديد حي
        var rowsA = await h.FamilyTokensAsync(familyA);
        Assert.Contains(rowsA, t => t.TokenHash == RefreshSessionHarness.Hash(deviceA.RefreshToken)
                                    && t.RevokedReason == RefreshTokenRevocationReason.Rotated);
        Assert.Equal(1, await h.LiveCountAsync(familyA));

        var fresh = await h.FindTokenAsync(result.Data.RefreshToken);
        Assert.Equal(familyA, fresh!.FamilyId);
        Assert.Null(fresh.RevokedAt);

        // والزوج الجديد شغال فعلاً
        var refresh = await h.Service.RefreshTokenAsync(null, result.Data.RefreshToken, "device-A");
        Assert.True(refresh.IsSuccess);
    }

    [Fact]
    public async Task An_invalid_session_token_is_rejected_before_touching_any_session()
    {
        await using var h = new RefreshSessionHarness();
        var deviceA = await h.LoginAsync("device-A");
        var deviceB = await h.LoginAsync("device-B");

        var result = await h.Service.ChangePasswordAsync(
            h.User.Id, RefreshSessionHarness.Password, "NewPass1234", "not-a-real-token", "device-A");

        Assert.False(result.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionInvalid, result.Code);

        var familyB = (await h.FindTokenAsync(deviceB.RefreshToken))!.FamilyId!.Value;
        Assert.Equal(1, await h.LiveCountAsync(familyB));
    }
}
