using Microsoft.Extensions.Configuration;

namespace Tawasol.Application.Common.Settings;

// أعمار الجلسة كلها من مكان واحد (قسم Auth في الإعدادات) بقيم افتراضية
// هي المحسومة: access 15 دقيقة، refresh انزلاقي 30 يوم بسقف مطلق 90 يوم،
// وفترة سماح 30 ثانية للسلف المباشر. مفيش أرقام سحرية متناثرة في الكود.
public sealed class AuthSessionOptions
{
    public const string SectionName = "Auth";

    public const int DefaultAccessTokenMinutes = 15;
    public const int DefaultRefreshTokenSlidingDays = 30;
    public const int DefaultRefreshTokenAbsoluteDays = 90;
    public const int DefaultRefreshReuseGraceSeconds = 30;

    public int AccessTokenMinutes { get; init; } = DefaultAccessTokenMinutes;
    public int RefreshTokenSlidingDays { get; init; } = DefaultRefreshTokenSlidingDays;
    public int RefreshTokenAbsoluteDays { get; init; } = DefaultRefreshTokenAbsoluteDays;
    public int RefreshReuseGraceSeconds { get; init; } = DefaultRefreshReuseGraceSeconds;

    public TimeSpan AccessTokenLifetime =>
        TimeSpan.FromMinutes(Positive(AccessTokenMinutes, DefaultAccessTokenMinutes));

    public TimeSpan RefreshSlidingLifetime =>
        TimeSpan.FromDays(Positive(RefreshTokenSlidingDays, DefaultRefreshTokenSlidingDays));

    public TimeSpan RefreshAbsoluteLifetime =>
        TimeSpan.FromDays(Positive(RefreshTokenAbsoluteDays, DefaultRefreshTokenAbsoluteDays));

    public TimeSpan ReuseGrace =>
        TimeSpan.FromSeconds(RefreshReuseGraceSeconds < 0
            ? DefaultRefreshReuseGraceSeconds
            : RefreshReuseGraceSeconds);

    public static AuthSessionOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);

        return new AuthSessionOptions
        {
            AccessTokenMinutes = section.GetValue<int?>(nameof(AccessTokenMinutes)) ?? DefaultAccessTokenMinutes,
            RefreshTokenSlidingDays = section.GetValue<int?>(nameof(RefreshTokenSlidingDays)) ?? DefaultRefreshTokenSlidingDays,
            RefreshTokenAbsoluteDays = section.GetValue<int?>(nameof(RefreshTokenAbsoluteDays)) ?? DefaultRefreshTokenAbsoluteDays,
            RefreshReuseGraceSeconds = section.GetValue<int?>(nameof(RefreshReuseGraceSeconds)) ?? DefaultRefreshReuseGraceSeconds
        };
    }

    private static int Positive(int value, int fallback) => value > 0 ? value : fallback;
}
