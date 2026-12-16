using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// عقد الـAPI: شكل الرد الناجح والفاشل للتجديد، توافق الجسم القديم،
// ومهمة تنضيف الرموز المنتهية نهائياً.
public class RefreshTokenContractTests
{
    private static readonly JsonSerializerOptions CamelCase =
        new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [Fact]
    public async Task The_legacy_body_with_an_expired_access_token_still_refreshes()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        // الجسم القديم { expiredToken, refreshToken } من غير deviceId
        var result = await h.Service.RefreshTokenAsync(login.Token, login.RefreshToken);

        Assert.True(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.Data!.Token));
        Assert.NotEqual(login.RefreshToken, result.Data.RefreshToken);
    }

    [Fact]
    public async Task The_success_payload_keeps_every_old_field_and_adds_the_expiries()
    {
        await using var h = new RefreshSessionHarness();
        var login = await h.LoginAsync("device-A");

        var json = JsonSerializer.Serialize(login, CamelCase);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        foreach (var field in new[]
                 {
                     "id", "token", "refreshToken", "fullName", "phoneNumber",
                     "role", "points", "rankTitle", "canViewLogs",
                     "accessTokenExpiresAtUtc", "refreshTokenExpiresAtUtc"
                 })
        {
            Assert.True(root.TryGetProperty(field, out _), $"الحقل الناقص: {field}");
        }

        Assert.Equal("GeneralUser", root.GetProperty("role").GetString());
        Assert.False(root.TryGetProperty("code", out _));
    }

    [Fact]
    public async Task The_failure_payload_is_a_result_with_a_stable_code()
    {
        await using var h = new RefreshSessionHarness();
        await h.LoginAsync("device-A");

        var result = await h.Service.RefreshTokenAsync(null, "unknown-token", null);
        var json = JsonSerializer.Serialize(result, CamelCase);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.False(root.GetProperty("isSuccess").GetBoolean());
        Assert.Equal(SessionErrorCodes.SessionInvalid, root.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
        Assert.Equal(JsonValueKind.Array, root.GetProperty("errors").ValueKind);

        // مفيش أي أثر للرمز المقدَّم في الرد
        Assert.DoesNotContain("unknown-token", json);
    }

    [Fact]
    public async Task A_plain_failure_without_a_code_keeps_the_old_shape()
    {
        var json = JsonSerializer.Serialize(
            Result<bool>.Failure("خطأ", "فشلت العملية"), CamelCase);

        Assert.DoesNotContain("\"code\"", json);
        Assert.Contains("\"isSuccess\":false", json);
    }
}

public class RefreshTokenCleanupTests
{
    [Fact]
    public async Task Cleanup_deletes_only_tokens_whose_absolute_cap_passed_over_30_days_ago()
    {
        await using var h = new RefreshSessionHarness();
        var now = DateTime.UtcNow;
        var userId = h.User.Id;

        var longDead = new RefreshToken(userId, Hash("a"), now.AddDays(-70), Guid.NewGuid(), now.AddDays(-40));
        var recentlyCapped = new RefreshToken(userId, Hash("b"), now.AddDays(-10), Guid.NewGuid(), now.AddDays(-10));
        var active = new RefreshToken(userId, Hash("c"), now.AddDays(30), Guid.NewGuid(), now.AddDays(30));
        var revokedRecently = new RefreshToken(userId, Hash("d"), now.AddDays(5), Guid.NewGuid(), now.AddDays(5));
        revokedRecently.Revoke(RefreshTokenRevocationReason.Logout, now.AddDays(-2));

        h.Context.RefreshTokens.AddRange(longDead, recentlyCapped, active, revokedRecently);
        await h.Context.SaveChangesAsync();

        var service = new RefreshTokenMaintenanceService(
            h.Context, NullLogger<RefreshTokenMaintenanceService>.Instance);

        var deleted = await service.DeleteExhaustedTokensAsync();

        Assert.Equal(1, deleted);
        Assert.Null(await h.Context.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Id == longDead.Id));
        Assert.NotNull(await h.Context.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Id == recentlyCapped.Id));
        Assert.NotNull(await h.Context.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Id == active.Id));
        Assert.NotNull(await h.Context.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Id == revokedRecently.Id));
    }

    private static string Hash(string value) => RefreshSessionHarness.Hash(value);
}
