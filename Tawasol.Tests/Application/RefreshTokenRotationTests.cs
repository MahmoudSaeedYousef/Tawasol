using Microsoft.EntityFrameworkCore;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Domain.Entities;
using Xunit;

namespace Tawasol.Tests.Application;

// تدوير رمز التجديد: التدوير العادي، فترة السماح للسلف المباشر، كشف
// إعادة الاستخدام الحقيقي، الانتهاء الانزلاقي والمطلق، التزامن،
// والخروج والأجهزة المتعددة.
public class RefreshTokenRotationTests
{
    [Fact]
    public async Task Refresh_rotates_the_presented_token_inside_the_same_family()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        var first = await h.FindTokenAsync(login.RefreshToken);
        Assert.NotNull(first);
        Assert.NotNull(first!.FamilyId);                    // رمز الدخول بيفتح عائلة جديدة
        Assert.NotNull(first.AbsoluteExpiresAt);
        Assert.NotNull(first.DeviceIdHash);                 // الجهاز اتربط بالجلسة (هاش)
        var absolute = first.AbsoluteExpiresAt!.Value;

        var refresh = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");
        Assert.True(refresh.IsSuccess);

        var rotated = await h.FindTokenAsync(login.RefreshToken);
        var fresh = await h.FindTokenAsync(refresh.Data!.RefreshToken);

        Assert.NotNull(rotated!.RevokedAt);
        Assert.Equal(RefreshTokenRevocationReason.Rotated, rotated.RevokedReason);
        Assert.Equal(fresh!.Id, rotated.ReplacedByTokenId);
        Assert.Equal(rotated.FamilyId, fresh.FamilyId);
        Assert.Equal(absolute, fresh.AbsoluteExpiresAt);
        Assert.Equal(rotated.Id, fresh.ParentTokenId);
        Assert.Equal(rotated.DeviceIdHash, fresh.DeviceIdHash);

        // النص الصريح مش في القاعدة: هاش SHA-256 بس
        Assert.NotEqual(login.RefreshToken, fresh.TokenHash);
        Assert.Matches("^[0-9A-F]{64}$", fresh.TokenHash);
        Assert.Equal(1, await h.LiveCountAsync(rotated.FamilyId!.Value));
    }

    [Fact]
    public async Task Replaying_the_direct_predecessor_within_the_grace_window_succeeds()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        var first = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");
        Assert.True(first.IsSuccess);

        // الرد الأول ضاع في الشبكة: العميل بيعيد بنفس الرمز القديم
        var replay = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");

        Assert.True(replay.IsSuccess);
        Assert.NotEqual(first.Data!.RefreshToken, replay.Data!.RefreshToken);

        var familyId = (await h.FindTokenAsync(login.RefreshToken))!.FamilyId!.Value;
        var rows = await h.FamilyTokensAsync(familyId);

        Assert.Equal(1, await h.LiveCountAsync(familyId));
        Assert.DoesNotContain(rows, t => t.RevokedReason == RefreshTokenRevocationReason.ReuseDetected);
        Assert.True((await h.Service.RefreshTokenAsync(null, replay.Data.RefreshToken, "device-A")).IsSuccess);
    }

    [Fact]
    public async Task Reuse_after_the_grace_window_revokes_only_that_family()
    {
        await using var h = new RefreshSessionHarness();
        var deviceB = await h.LoginAsync("device-B");

        var now = DateTime.UtcNow;
        var family = Guid.NewGuid();

        var successor = await h.SeedTokenAsync(
            "successor", now.AddDays(30), now.AddDays(90), family, deviceIdHash: null);

        // السلف اتدوّر من 60 ثانية: خارج نافذة السماح
        await h.SeedTokenAsync(
            "stale", now.AddDays(30), now.AddDays(90), family,
            replacedByTokenId: successor.Id,
            revokedReason: RefreshTokenRevocationReason.Rotated,
            revokedAt: now.AddSeconds(-60));

        var replay = await h.Service.RefreshTokenAsync(null, "stale");

        Assert.False(replay.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionReuseDetected, replay.Code);

        var rowsA = await h.FamilyTokensAsync(family);
        Assert.All(rowsA, t => Assert.NotNull(t.RevokedAt));
        Assert.Contains(rowsA, t => t.RevokedReason == RefreshTokenRevocationReason.ReuseDetected);

        // الجهاز التاني لنفس المستخدم ما اتأثرش
        var familyB = (await h.FindTokenAsync(deviceB.RefreshToken))!.FamilyId!.Value;
        Assert.Equal(1, await h.LiveCountAsync(familyB));
        Assert.True((await h.Service.RefreshTokenAsync(null, deviceB.RefreshToken, "device-B")).IsSuccess);
    }

    [Fact]
    public async Task Replaying_a_token_older_than_the_direct_predecessor_is_reuse()
    {
        await using var h = new RefreshSessionHarness();

        var now = DateTime.UtcNow;
        var family = Guid.NewGuid();

        var live = await h.SeedTokenAsync("live", now.AddDays(30), now.AddDays(90), family);

        var middle = await h.SeedTokenAsync(
            "middle", now.AddDays(30), now.AddDays(90), family,
            replacedByTokenId: live.Id,
            revokedReason: RefreshTokenRevocationReason.Rotated,
            revokedAt: now.AddSeconds(-1));

        await h.SeedTokenAsync(
            "oldest", now.AddDays(30), now.AddDays(90), family,
            replacedByTokenId: middle.Id,
            revokedReason: RefreshTokenRevocationReason.Rotated,
            revokedAt: now.AddSeconds(-2));

        // الرمز الأقدم مش السلف المباشر للرمز النشط، حتى لو لسه في زمن السماح
        var replay = await h.Service.RefreshTokenAsync(null, "oldest");

        Assert.False(replay.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionReuseDetected, replay.Code);
        Assert.Equal(0, await h.LiveCountAsync(family));
    }

    [Fact]
    public async Task A_token_from_a_family_closed_for_another_reason_is_reuse()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");
        var familyId = (await h.FindTokenAsync(login.RefreshToken))!.FamilyId!.Value;

        Assert.True((await h.Service.LogoutAsync(null, login.RefreshToken)).IsSuccess);

        var replay = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");

        Assert.False(replay.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionReuseDetected, replay.Code);
        Assert.Equal(0, await h.LiveCountAsync(familyId));
    }

    [Fact]
    public async Task An_expired_sliding_token_returns_SESSION_EXPIRED_without_a_punitive_revoke()
    {
        await using var h = new RefreshSessionHarness();
        var now = DateTime.UtcNow;

        await h.SeedTokenAsync("expired-sliding", now.AddMinutes(-1), now.AddDays(30));

        var result = await h.Service.RefreshTokenAsync(null, "expired-sliding");

        Assert.False(result.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionExpired, result.Code);
        Assert.Null((await h.FindTokenAsync("expired-sliding"))!.RevokedAt);
    }

    [Fact]
    public async Task Refresh_near_the_absolute_cap_never_extends_it()
    {
        await using var h = new RefreshSessionHarness();
        var now = DateTime.UtcNow;
        var cap = now.AddMinutes(5);

        await h.SeedTokenAsync("near-cap", cap, cap);

        var refresh = await h.Service.RefreshTokenAsync(null, "near-cap");
        Assert.True(refresh.IsSuccess);

        var fresh = await h.FindTokenAsync(refresh.Data!.RefreshToken);
        Assert.Equal(cap, fresh!.AbsoluteExpiresAt);
        Assert.True(fresh.ExpiresAt <= cap);
        Assert.True(refresh.Data.RefreshTokenExpiresAtUtc <= cap);
    }

    [Fact]
    public async Task A_token_past_the_absolute_cap_returns_SESSION_EXPIRED()
    {
        await using var h = new RefreshSessionHarness();
        var now = DateTime.UtcNow;

        await h.SeedTokenAsync("past-cap", now.AddDays(30), now.AddSeconds(-1));

        var result = await h.Service.RefreshTokenAsync(null, "past-cap");

        Assert.False(result.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionExpired, result.Code);
    }

    [Fact]
    public async Task An_unknown_token_returns_SESSION_INVALID_without_touching_any_session()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        var result = await h.Service.RefreshTokenAsync(null, "not-a-real-refresh-token", "device-A");

        Assert.False(result.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionInvalid, result.Code);

        var familyId = (await h.FindTokenAsync(login.RefreshToken))!.FamilyId!.Value;
        Assert.Equal(1, await h.LiveCountAsync(familyId));
    }

    [Fact]
    public async Task Two_parallel_refreshes_with_the_same_token_leave_one_live_session()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        // طلبان متزامنان بنفس الرمز، كل واحد في نطاقه الخاص
        var tasks = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var context = h.NewContext();
            var service = h.CreateService(context);
            return await service.RefreshTokenAsync(null, login.RefreshToken, "device-A");
        });

        var results = await Task.WhenAll(tasks);

        var familyId = (await h.FindTokenAsync(login.RefreshToken))!.FamilyId!.Value;

        Assert.Equal(1, await h.LiveCountAsync(familyId));
        Assert.All(results, r => Assert.True(r.IsSuccess, r.Code));
        Assert.DoesNotContain(results, r => r.Code == SessionErrorCodes.SessionReuseDetected);
    }

    [Fact]
    public async Task Two_logins_are_two_families_and_logout_closes_only_one()
    {
        await using var h = new RefreshSessionHarness();
        var deviceA = await h.LoginAsync("device-A");
        var deviceB = await h.LoginAsync("device-B");

        var familyA = (await h.FindTokenAsync(deviceA.RefreshToken))!.FamilyId!.Value;
        var familyB = (await h.FindTokenAsync(deviceB.RefreshToken))!.FamilyId!.Value;
        Assert.NotEqual(familyA, familyB);

        h.User.UpdateDeviceToken("fcm-device-A");
        await h.Context.SaveChangesAsync();

        var logout = await h.Service.LogoutAsync(null, deviceA.RefreshToken, "fcm-device-A", "device-A");
        Assert.True(logout.IsSuccess);

        Assert.Equal(0, await h.LiveCountAsync(familyA));
        Assert.Equal(1, await h.LiveCountAsync(familyB));

        var stored = await h.FindTokenAsync(deviceA.RefreshToken);
        Assert.Equal(RefreshTokenRevocationReason.Logout, stored!.RevokedReason);

        await using var freshContext = h.NewContext();
        var storedUser = await freshContext.Users.AsNoTracking().FirstAsync(u => u.Id == h.User.Id);
        Assert.Null(storedUser.DeviceToken);

        // الجهاز التاني بيكمّل عادي
        Assert.True((await h.Service.RefreshTokenAsync(null, deviceB.RefreshToken, "device-B")).IsSuccess);
    }

    [Fact]
    public async Task Logout_works_without_an_access_token_and_is_idempotent()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        var first = await h.Service.LogoutAsync(null, login.RefreshToken);
        var second = await h.Service.LogoutAsync(null, login.RefreshToken);
        var unknown = await h.Service.LogoutAsync(null, "unknown-token");

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.True(unknown.IsSuccess);

        var row = await h.FindTokenAsync(login.RefreshToken);
        Assert.Equal(RefreshTokenRevocationReason.Logout, row!.RevokedReason);
    }
}
