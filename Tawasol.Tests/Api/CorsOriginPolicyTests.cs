using Tawasol.API.Cors;
using Xunit;

namespace Tawasol.Tests.Api;

// CORS: Flutter Web على localhost ببورت عشوائي كان بيتحجب من API الإنتاج
// (preflight 204 من غير Access-Control-Allow-Origin) فالبيانات صفر وSignalR واقف.
public class CorsOriginPolicyTests
{
    private static readonly string[] Configured = ["https://wasel.orderly365.top", "https://app.orderly365.top"];

    [Theory]
    [InlineData("http://localhost:49231")] // بورت Flutter Web اللي ظهرت عليه المشكلة
    [InlineData("http://localhost:3000")]
    [InlineData("https://localhost:8443")]
    [InlineData("http://localhost")]
    [InlineData("http://127.0.0.1:49231")]
    [InlineData("http://[::1]:49231")]
    public void Loopback_on_any_port_is_allowed(string origin) =>
        Assert.True(CorsOriginPolicy.IsAllowed(origin, Configured));

    [Fact]
    public void Loopback_is_allowed_even_without_configured_origins() =>
        Assert.True(CorsOriginPolicy.IsAllowed("http://localhost:49231", []));

    [Theory]
    [InlineData("https://wasel.orderly365.top")]
    [InlineData("https://wasel.orderly365.top/")]
    [InlineData("HTTPS://WASEL.ORDERLY365.TOP")]
    [InlineData("https://app.orderly365.top")] // سب دومين Flutter Web بيكلم الـAPI cross-origin
    public void Configured_production_origin_is_allowed(string origin) =>
        Assert.True(CorsOriginPolicy.IsAllowed(origin, Configured));

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("https://evil-wasel.orderly365.top")]
    [InlineData("https://wasel.orderly365.top.evil.example")]
    [InlineData("https://sub.wasel.orderly365.top")]
    [InlineData("http://wasel.orderly365.top")] // http مش في القائمة المضبوطة
    [InlineData("http://app.orderly365.top")]
    [InlineData("https://app.orderly365.top.evil.example")]
    [InlineData("http://localhost.evil.example:49231")]
    [InlineData("http://evil-localhost:49231")]
    [InlineData("http://127.0.0.1.evil.example:49231")]
    [InlineData("http://localhost@evil.example:49231")]
    [InlineData("http://localhost:49231/path")]
    [InlineData("ftp://localhost:49231")]
    [InlineData("*")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_rejected(string? origin) =>
        Assert.False(CorsOriginPolicy.IsAllowed(origin, Configured));
}
