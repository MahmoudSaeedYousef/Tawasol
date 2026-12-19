using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Features.Admin.Commands.SaveAppReleaseManifest;
using Tawasol.Application.Features.Admin.Commands.UpdateAppReleaseOperations;
using Tawasol.Application.Features.Admin.Queries.GetAppClientVersionStats;
using Tawasol.Application.Features.Admin.Queries.GetAppReleaseChangeLogs;
using Tawasol.Application.Features.AppReleases.Queries.GetAppReleaseManifest;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// بيان إصدار التطبيق: مسودة بلا توقيع لا تُنشر، توقيع نفس المسودة،
// رقم تسلسلي متزايد، رفض البيانات غير المنطقية، إيقاف وتدرج فعّال
// لا يتجاوز السقف الموقّع، تدقيق كامل قبل/بعد بسبب وفاعل، وعدّ
// نسخ عملاء مجمّع بلا أي معرّف. كل القيم أمثلة تجريبية، والتوقيع
// هنا شكلي لاختبار العقد لا مفتاح حقيقي.
public class AppReleaseManifestTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly string FakeSignature =
        Convert.ToBase64String(new byte[64]);
    private const string Sha =
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    // وقت نشر واحد ثابت لكل الأوامر: توقيع نفس المسودة لازم يطابق
    // حمولتها بالحرف، فأي اختلاف وقت يكسر المطابقة.
    private static readonly DateTime Published = DateTime.UtcNow.AddHours(-1);
    private const string CertSha =
        "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static SaveAppReleaseManifestCommand Command(
        long seq = 1,
        int versionCode = 2,
        int minSupported = 1,
        string urgency = AppReleaseUrgencies.Optional,
        DateTime? forceFrom = null,
        string? forceReason = null,
        string? criticalReason = null,
        int rollout = 100,
        string downloadUrl = "https://wasel.orderly365.top/download/wasel-1.0.1-2.apk",
        string sha256 = Sha,
        string? signature = null,
        string? keyId = null,
        string reason = "نشر بيان تجريبي") => new(
        AppReleaseChannels.Stable, AppReleasePlatforms.Android,
        SchemaVersion: 1, ManifestSeq: seq, VersionCode: versionCode,
        VersionName: "1.0.1", MinSupportedVersionCode: minSupported,
        Urgency: urgency, ForceFromUtc: forceFrom,
        ForceReasonCategory: forceReason, DownloadUrl: downloadUrl,
        FileSizeBytes: 10_000_000, Sha256: sha256,
        SigningCertSha256: CertSha,
        PublishedAtUtc: Published,
        ReleaseNotesAr: "إصلاحات وتحسينات.", ReleaseNotesEn: null,
        RolloutPercent: rollout, MessageAr: null,
        CriticalReasonAr: criticalReason,
        SupportUrl: "https://wasel.orderly365.top",
        MinAndroidApi: 26, Abi: "arm64-v8a", ExpiresAtUtc: null,
        Signature: signature, KeyId: keyId, Paused: false,
        Reason: reason, ActorId: Actor);

    [Fact]
    public async Task Unsigned_draft_is_not_published_then_signing_same_draft_publishes_it()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var get = new GetAppReleaseManifestQueryHandler(repository);

        // المسودة بمعرّف المفتاح من الأول: المعرّف جزء من الحمولة
        // الموقّعة، فبيتثبّت قبل التوقيع الخارجي.
        var draft = await save.Handle(
            Command(keyId: "wasel-release-2026"), default);
        Assert.True(draft.IsSuccess);
        Assert.False(draft.Data!.IsSigned);

        var unpublished = await get.Handle(
            new GetAppReleaseManifestQuery("stable", "android", ClientVersionCode: 1),
            default);
        Assert.False(unpublished.IsSuccess);
        Assert.Equal(
            GetAppReleaseManifestQueryHandler.NotPublishedCode, unpublished.Code);

        // توقيع نفس المسودة بنفس الرقم التسلسلي والحمولة.
        var signed = await save.Handle(
            Command(signature: FakeSignature, keyId: "wasel-release-2026",
                reason: "توقيع البيان"), default);
        Assert.True(signed.IsSuccess);
        Assert.True(signed.Data!.IsSigned);
        Assert.Equal(draft.Data.SignedPayload, signed.Data.SignedPayload);

        var published = await get.Handle(
            new GetAppReleaseManifestQuery("stable", "android", ClientVersionCode: 1),
            default);
        Assert.True(published.IsSuccess);
        Assert.Equal(2, published.Data!.VersionCode);
        Assert.StartsWith("\"", published.Data.ETag);
    }

    [Fact]
    public async Task Manifest_seq_must_increase_after_signing()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);

        Assert.True((await save.Handle(
            Command(seq: 5, signature: FakeSignature, keyId: "k1"), default)).IsSuccess);
        // نفس الرقم أو أقل يترفض: بيان قديم ما يرجعش.
        Assert.False((await save.Handle(
            Command(seq: 5, signature: FakeSignature, keyId: "k1"), default)).IsSuccess);
        Assert.False((await save.Handle(
            Command(seq: 4, signature: FakeSignature, keyId: "k1"), default)).IsSuccess);
        Assert.True((await save.Handle(
            Command(seq: 6, signature: FakeSignature, keyId: "k1"), default)).IsSuccess);
    }

    [Theory]
    // حد أدنى أكبر من الإصدار نفسه
    [InlineData(2, 3, AppReleaseUrgencies.Optional, null, null, 100,
        "https://wasel.orderly365.top/download/wasel.apk", Sha)]
    // حد أدنى أعلى من 1 من غير إلحاح معلن
    [InlineData(2, 2, AppReleaseUrgencies.Optional, null, null, 100,
        "https://wasel.orderly365.top/download/wasel.apk", Sha)]
    // إجبار من غير تصنيف سبب
    [InlineData(2, 2, AppReleaseUrgencies.Forced, null, "سبب", 100,
        "https://wasel.orderly365.top/download/wasel.apk", Sha)]
    // إجبار من غير سبب مفهوم للمستخدم
    [InlineData(2, 2, AppReleaseUrgencies.Forced, "security", null, 100,
        "https://wasel.orderly365.top/download/wasel.apk", Sha)]
    // إجبار بتدرج أقل من الكل
    [InlineData(2, 2, AppReleaseUrgencies.Forced, "security", "سبب", 50,
        "https://wasel.orderly365.top/download/wasel.apk", Sha)]
    // تدرج بره الحدود
    [InlineData(2, 1, AppReleaseUrgencies.Optional, null, null, 101,
        "https://wasel.orderly365.top/download/wasel.apk", Sha)]
    // رابط تنزيل بره نطاقنا
    [InlineData(2, 1, AppReleaseUrgencies.Optional, null, null, 100,
        "https://example.com/wasel.apk", Sha)]
    // رابط مش HTTPS
    [InlineData(2, 1, AppReleaseUrgencies.Optional, null, null, 100,
        "http://wasel.orderly365.top/download/wasel.apk", Sha)]
    // بصمة ناقصة
    [InlineData(2, 1, AppReleaseUrgencies.Optional, null, null, 100,
        "https://wasel.orderly365.top/download/wasel.apk", "abc")]
    public async Task Illogical_manifests_are_rejected(
        int versionCode, int minSupported, string urgency,
        string? forceReason, string? criticalReason, int rollout,
        string downloadUrl, string sha256)
    {
        await using var context = NewContext();
        var save = new SaveAppReleaseManifestCommandHandler(
            new AppReleaseRepository(context));
        var result = await save.Handle(Command(
            versionCode: versionCode, minSupported: minSupported,
            urgency: urgency, forceReason: forceReason,
            criticalReason: criticalReason, rollout: rollout,
            downloadUrl: downloadUrl, sha256: sha256), default);
        Assert.False(result.IsSuccess);
        Assert.Empty(context.AppReleaseManifests);
    }

    [Fact]
    public async Task Urgent_with_announced_force_date_and_reason_is_accepted()
    {
        await using var context = NewContext();
        var save = new SaveAppReleaseManifestCommandHandler(
            new AppReleaseRepository(context));
        var result = await save.Handle(Command(
            minSupported: 2, urgency: AppReleaseUrgencies.Urgent,
            forceFrom: DateTime.UtcNow.AddDays(7),
            forceReason: AppReleaseForceReasons.Compatibility,
            criticalReason: "النسخة القديمة هتقف بعد الموعد المعلن.",
            signature: FakeSignature, keyId: "k1"), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Data!.MinSupportedVersionCode);
    }

    [Fact]
    public async Task Pause_and_effective_rollout_only_restrict_and_change_etag_not_signed_payload()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);

        var signed = await save.Handle(Command(
            rollout: 50, signature: FakeSignature, keyId: "k1"), default);
        Assert.True(signed.IsSuccess);

        // الفعّال ما يتجاوزش السقف الموقّع.
        var tooMuch = await operations.Handle(new(
            "stable", "android", Paused: false, EffectiveRolloutPercent: 80,
            Reason: "توسيع التدرج", ActorId: Actor), default);
        Assert.False(tooMuch.IsSuccess);

        var paused = await operations.Handle(new(
            "stable", "android", Paused: true, EffectiveRolloutPercent: 10,
            Reason: "إيقاف طارئ لعيب ظهر", ActorId: Actor), default);
        Assert.True(paused.IsSuccess);
        Assert.True(paused.Data!.Paused);
        Assert.Equal(10, paused.Data.EffectiveRolloutPercent);
        Assert.Equal(50, paused.Data.RolloutPercent);
        // التوقيع والحمولة زي ما هما، والـETag اتغيّر عشان الإيقاف يوصل.
        Assert.Equal(signed.Data!.SignedPayload, paused.Data.SignedPayload);
        Assert.NotEqual(signed.Data.ETag, paused.Data.ETag);
    }

    [Fact]
    public async Task Every_change_is_audited_with_actor_reason_and_before_after()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);
        var logs = new GetAppReleaseChangeLogsQueryHandler(repository);

        await save.Handle(Command(keyId: "k1", reason: "إنشاء البيان"), default);
        await save.Handle(Command(
            signature: FakeSignature, keyId: "k1", reason: "توقيع البيان"), default);
        await operations.Handle(new(
            "stable", "android", Paused: true, EffectiveRolloutPercent: null,
            Reason: "إيقاف للمراجعة", ActorId: Actor), default);

        var result = await logs.Handle(
            new GetAppReleaseChangeLogsQuery("stable", "android"), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Data!.Count);
        Assert.All(result.Data, log =>
        {
            Assert.Equal(Actor, log.ActorId);
            Assert.False(string.IsNullOrWhiteSpace(log.Reason));
            Assert.False(string.IsNullOrWhiteSpace(log.AfterJson));
        });
        // الأحدث الأول، وأول إنشاء مالوش قبل.
        Assert.Equal(
            AppReleaseManifestChangeActions.OperationsUpdated, result.Data[0].Action);
        Assert.Equal(AppReleaseManifestChangeActions.Created, result.Data[2].Action);
        Assert.Null(result.Data[2].BeforeJson);
        Assert.NotNull(result.Data[0].BeforeJson);
    }

    [Fact]
    public async Task Client_version_checks_are_aggregated_without_identifiers()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var get = new GetAppReleaseManifestQueryHandler(repository);
        var stats = new GetAppClientVersionStatsQueryHandler(repository);

        await get.Handle(new("stable", "android", ClientVersionCode: 1), default);
        await get.Handle(new("stable", "android", ClientVersionCode: 1), default);
        await get.Handle(new("stable", "android", ClientVersionCode: 2), default);
        // رقم بره الحدود بيتهمل ولا يوقف الفحص.
        await get.Handle(new("stable", "android", ClientVersionCode: -5), default);
        await get.Handle(new("stable", "android", ClientVersionCode: null), default);

        var result = await stats.Handle(
            new GetAppClientVersionStatsQuery("stable", "android", Days: 30), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Data!.Count);
        Assert.Equal(2, result.Data[0].VersionCode);
        Assert.Equal(1, result.Data[0].CheckCount);
        Assert.Equal(1, result.Data[1].VersionCode);
        Assert.Equal(2, result.Data[1].CheckCount);
        // صفان مجمّعان بس، لا صف لكل فحص.
        Assert.Equal(2, context.AppClientVersionStats.Count());
    }

    [Fact]
    public void Canonical_payload_is_deterministic_and_excludes_operations()
    {
        var data = new AppReleaseManifestData(
            "stable", "android", 1, 7, 2, "1.0.1", 1,
            AppReleaseUrgencies.Optional, null, null,
            "https://wasel.orderly365.top/download/wasel.apk",
            1000, Sha, CertSha,
            new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc),
            "ملاحظات", null, 50, null, null, null, 26, "arm64-v8a",
            null, FakeSignature, "k1", Paused: false);
        var manifest = new AppReleaseManifest(data, Actor);
        var first = AppReleaseManifestCanonical.Build(manifest);
        Assert.Equal(first, AppReleaseManifestCanonical.Build(manifest));
        Assert.DoesNotContain("paused", first);
        Assert.DoesNotContain("effectiveRollout", first);
        Assert.Contains("\"manifestSeq\":7", first);
        Assert.Contains("\"keyId\":\"k1\"", first);
    }
}
