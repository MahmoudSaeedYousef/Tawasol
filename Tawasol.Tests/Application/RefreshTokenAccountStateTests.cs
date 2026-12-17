using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// التعليق وحذف الحساب وتغيير الدور: كلها بتقفل الجلسات بالسبب الصحيح،
// والتجديد بعدها بيرد بالكود الثابت الصحيح، واستثناء إلغاء طلب الحذف
// أثناء فترة السماح بيفضل شغال زي ما هو.
public class RefreshTokenAccountStateTests
{
    [Fact]
    public async Task Suspension_revokes_the_families_with_the_suspended_reason()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");
        var familyId = (await h.FindTokenAsync(login.RefreshToken))!.FamilyId!.Value;

        var admin = new UserAdminService(
            h.Context, h.BuildUserManager(h.User).Object,
            Mock.Of<IIdentityService>(), NullLogger<UserAdminService>.Instance);

        var suspend = await admin.SetUserActiveAsync(h.User.Id, false, Guid.NewGuid());
        Assert.True(suspend.IsSuccess);

        var rows = await h.FamilyTokensAsync(familyId);
        Assert.NotEmpty(rows);
        Assert.All(rows, t => Assert.Equal(RefreshTokenRevocationReason.Suspended, t.RevokedReason));

        var refresh = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");
        Assert.False(refresh.IsSuccess);
        Assert.Equal(SessionErrorCodes.AccountSuspended, refresh.Code);
    }

    [Fact]
    public async Task A_deletion_pending_account_gets_ACCOUNT_DELETION_PENDING()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        // طلب حذف قديم عدّت مهلته: مفيش تجديد ولا استثناء
        h.User.RequestDeletion(DateTime.UtcNow.AddDays(-31));
        await h.Context.SaveChangesAsync();

        var refresh = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");

        Assert.False(refresh.IsSuccess);
        Assert.Equal(SessionErrorCodes.AccountDeletionPending, refresh.Code);
    }

    [Fact]
    public async Task A_deletion_request_inside_the_grace_window_can_still_refresh()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        // الاستثناء الحالي: صاحب طلب حذف قائم بيكمّل لحد إلغاء الطلب
        h.User.RequestDeletion(DateTime.UtcNow);
        await h.Context.SaveChangesAsync();

        var refresh = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");

        Assert.True(refresh.IsSuccess);
    }

    [Fact]
    public async Task Changing_the_role_revokes_every_family_with_the_role_changed_reason()
    {
        await using var h = new RefreshSessionHarness();
        var deviceA = await h.LoginAsync("device-A");
        var deviceB = await h.LoginAsync("device-B");

        var change = await h.Service.ChangeRoleAsync(h.User.Id, "Researcher");
        Assert.True(change.IsSuccess);

        var familyA = (await h.FindTokenAsync(deviceA.RefreshToken))!.FamilyId!.Value;
        var familyB = (await h.FindTokenAsync(deviceB.RefreshToken))!.FamilyId!.Value;

        Assert.Equal(0, await h.LiveCountAsync(familyA));
        Assert.Equal(0, await h.LiveCountAsync(familyB));

        var rows = await h.FamilyTokensAsync(familyA);
        Assert.All(rows, t => Assert.Equal(RefreshTokenRevocationReason.RoleChanged, t.RevokedReason));

        var refresh = await h.Service.RefreshTokenAsync(null, deviceA.RefreshToken, "device-A");
        Assert.False(refresh.IsSuccess);
        Assert.Equal(SessionErrorCodes.SessionReuseDetected, refresh.Code);
    }

    // القفل المؤقت عطل عابر مش إلغاء جلسة: الكود ACCOUNT_LOCKED
    // (والـendpoint بيحوّله 429 مع Retry-After)، والعائلة بتفضل حية
    // من غير أي إبطال أو حذف، وبعد انتهاء القفل نفس الرمز بيجدّد.
    [Fact]
    public async Task A_locked_out_account_gets_ACCOUNT_LOCKED_and_keeps_its_session()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");
        var familyId = (await h.FindTokenAsync(login.RefreshToken))!.FamilyId!.Value;

        h.LockedOut = true;
        h.User.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);

        var refresh = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");

        Assert.False(refresh.IsSuccess);
        Assert.Equal("ACCOUNT_LOCKED", refresh.Code);
        Assert.Equal(SessionErrorCodes.AccountLocked, refresh.Code);
        Assert.NotEqual(SessionErrorCodes.SessionRevoked, refresh.Code);

        // Retry-After حقيقي من نهاية القفل: حوالي 15 دقيقة
        Assert.NotNull(refresh.RetryAfterSeconds);
        Assert.InRange(refresh.RetryAfterSeconds!.Value, 14 * 60, 15 * 60);

        // الجلسة ما اتبطلتش ولا اتمسحت: صف واحد حي زي ما هو
        var rows = await h.FamilyTokensAsync(familyId);
        Assert.Single(rows);
        Assert.All(rows, t => Assert.Null(t.RevokedAt));
        Assert.All(rows, t => Assert.Null(t.RevokedReason));
        Assert.Equal(1, await h.LiveCountAsync(familyId));

        // القفل خلص: نفس الرمز اللي اترفض مؤقتاً بيجدّد ويدوّر عادي
        h.LockedOut = false;
        h.User.LockoutEnd = null;

        var afterLockout = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");

        Assert.True(afterLockout.IsSuccess);
        Assert.NotEqual(login.RefreshToken, afterLockout.Data!.RefreshToken);
        Assert.Equal(1, await h.LiveCountAsync(familyId));
    }

    [Fact]
    public async Task A_locked_out_account_without_a_lockout_end_still_keeps_its_session()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");
        var familyId = (await h.FindTokenAsync(login.RefreshToken))!.FamilyId!.Value;

        // قفل من غير وقت نهاية متاح: لسه عطل مؤقت، بس من غير Retry-After
        h.LockedOut = true;
        h.User.LockoutEnd = null;

        var refresh = await h.Service.RefreshTokenAsync(null, login.RefreshToken, "device-A");

        Assert.False(refresh.IsSuccess);
        Assert.Equal(SessionErrorCodes.AccountLocked, refresh.Code);
        Assert.Null(refresh.RetryAfterSeconds);
        Assert.Equal(1, await h.LiveCountAsync(familyId));
    }
}
