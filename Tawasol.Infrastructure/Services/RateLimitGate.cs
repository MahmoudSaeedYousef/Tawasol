using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Services;

// نسخة الذاكرة من مفتاح قواعد حد المحاولات وقائمة استثناءات
// التجربة (شوف IRateLimitGate). القراءة في كل طلب من نسخة
// ثابتة بتتبدل مرة واحدة بعد كل تحديث، فمفيش قفل على مسار
// الطلبات ومفيش قراءة قاعدة بيانات في فحص حد الساعة.
public class RateLimitGate(
    IServiceScopeFactory scopeFactory,
    ILogger<RateLimitGate> logger) : IRateLimitGate
{
    // التجديد التلقائي: نسخة تانية من السيرفر تلقط تغيير الحكيم
    // في خلال دقيقة، من غير ما كل طلب يضرب قاعدة البيانات.
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(1);

    private sealed record Snapshot(
        bool Enabled,
        HashSet<string> DeviceHashes,
        HashSet<Guid> UserIds,
        DateTime LoadedAtUtc);

    // قبل أول قراءة ناجحة: الحدود شغالة ومفيش استثناءات.
    private volatile Snapshot _snapshot = new(
        Enabled: true,
        DeviceHashes: [],
        UserIds: [],
        LoadedAtUtc: DateTime.MinValue);

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private DateTime _lastRefreshAttemptUtc = DateTime.MinValue;

    public bool IsEnabled
    {
        get
        {
            MaybeRefreshInBackground();
            return _snapshot.Enabled;
        }
    }

    public bool IsExemptDeviceHash(string? deviceFingerprintHash)
    {
        if (string.IsNullOrWhiteSpace(deviceFingerprintHash)) return false;
        MaybeRefreshInBackground();
        return _snapshot.DeviceHashes.Contains(
            deviceFingerprintHash.Trim().ToUpperInvariant());
    }

    public bool IsExemptUser(Guid? userId)
    {
        if (userId is null || userId == Guid.Empty) return false;
        MaybeRefreshInBackground();
        return _snapshot.UserIds.Contains(userId.Value);
    }

    public bool ShouldBypassDonationLimits(string? deviceFingerprintHash, Guid? userId) =>
        !IsEnabled
        || IsExemptDeviceHash(deviceFingerprintHash)
        || IsExemptUser(userId);

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            _lastRefreshAttemptUtc = DateTime.UtcNow;

            using var scope = scopeFactory.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
            var exemptions = scope.ServiceProvider
                .GetRequiredService<ITestExemptionRepository>();

            var enabled = await settings.GetBoolAsync(
                AppSettingKeys.RateLimitingEnabled, fallback: true, ct);
            var all = await exemptions.GetAllAsync(ct);

            _snapshot = new Snapshot(
                enabled,
                all.Where(e => e.Type == TestExemptionType.Device
                        && !string.IsNullOrEmpty(e.DeviceFingerprintHash))
                    .Select(e => e.DeviceFingerprintHash!.ToUpperInvariant())
                    .ToHashSet(),
                all.Where(e => e.Type == TestExemptionType.Account && e.UserId.HasValue)
                    .Select(e => e.UserId!.Value)
                    .ToHashSet(),
                DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // قاعدة البيانات مش جاهزة (ميجريشن لسه ما اتنفذتش
            // مثلاً): آخر نسخة معروفة بتفضل، والحدود ما بتقعش
            // بسبب فشل قراءة الاستثناءات.
            logger.LogWarning(ex,
                "Rate limit gate refresh failed; keeping the last known state (Enabled: {Enabled}).",
                _snapshot.Enabled);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private void MaybeRefreshInBackground()
    {
        var now = DateTime.UtcNow;
        if (now - _snapshot.LoadedAtUtc < RefreshInterval) return;
        if (now - _lastRefreshAttemptUtc < RefreshInterval) return;

        // محاولة واحدة في الخلفية، والطلب الحالي بيكمل بالنسخة
        // اللي معاه من غير انتظار.
        _lastRefreshAttemptUtc = now;
        _ = Task.Run(() => RefreshAsync());
    }
}
