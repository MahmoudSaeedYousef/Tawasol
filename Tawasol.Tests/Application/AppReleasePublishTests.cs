using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Common.Sharing;
using Tawasol.Application.Features.Admin.Commands.SaveAppReleaseManifest;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// قفل فجوة تفعيل بيان الإصدار: ملف مرقّم ثابت يُخدم من releases،
// واعتماد خدمة CI مقيّد لحفظ بيان موقّع فقط بتدقيق معروف المصدر.
// كل القيم هنا أمثلة تجريبية، والتوكن التجريبي مش قيمة حقيقية.
public class AppReleasePublishTests
{
    private const string TestToken = "test-only-publish-token";
    private static readonly string TestTokenHash = Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(TestToken))).ToLowerInvariant();
    private static readonly string FakeSignature =
        Convert.ToBase64String(new byte[64]);
    private const string Sha =
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string CertSha =
        "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public void Publish_token_accepts_only_the_exact_token()
    {
        Assert.True(ManifestPublishToken.IsConfigured(TestTokenHash));
        Assert.True(ManifestPublishToken.IsValid(TestToken, TestTokenHash));
        Assert.True(ManifestPublishToken.IsValid(
            TestToken, TestTokenHash.ToUpperInvariant()));
        Assert.False(ManifestPublishToken.IsValid("wrong-token", TestTokenHash));
        Assert.False(ManifestPublishToken.IsValid(null, TestTokenHash));
        Assert.False(ManifestPublishToken.IsValid("", TestTokenHash));
        Assert.False(ManifestPublishToken.IsValid(TestToken, null));
        Assert.False(ManifestPublishToken.IsValid(TestToken, ""));
        Assert.False(ManifestPublishToken.IsConfigured("not-a-hash"));
        Assert.False(ManifestPublishToken.IsValid(TestToken, "not-a-hash"));
    }

    [Theory]
    [InlineData("wasel-1.0.1-2-0123456789ab.apk", true)]
    [InlineData("wasel-1.0-2-0123456789ab.apk", true)]
    [InlineData("wasel.apk", false)]
    [InlineData("Wasel.apk", false)]
    [InlineData("wasel-1.0.1-2-0123456789AB.apk", false)]
    [InlineData("wasel-1.0.1-2-0123456789a.apk", false)]
    [InlineData("wasel-1.0.1-2-0123456789abc.apk", false)]
    [InlineData("wasel-1.0.1-x-0123456789ab.apk", false)]
    [InlineData("../wasel-1.0.1-2-0123456789ab.apk", false)]
    [InlineData("releases/wasel-1.0.1-2-0123456789ab.apk", false)]
    [InlineData("..\\wasel-1.0.1-2-0123456789ab.apk", false)]
    [InlineData("wasel-1.0.1-2-0123456789ab.apk\n", false)]
    [InlineData("wasel-1.0.1-2-0123456789ab.apk ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Versioned_file_name_pattern_is_strict(string? fileName, bool expected)
    {
        Assert.Equal(expected, AppDownload.IsVersionedFileName(fileName));
    }

    [Fact]
    public void Versioned_path_resolves_inside_releases_beside_the_public_apk()
    {
        var apkPath = Path.GetFullPath("/app/App_Data/downloads/Wasel.apk");

        Assert.Equal(
            Path.GetFullPath(
                "/app/App_Data/downloads/releases/wasel-1.0.1-2-0123456789ab.apk"),
            AppDownload.ResolveVersionedPath(
                apkPath, "wasel-1.0.1-2-0123456789ab.apk"));
        Assert.Null(AppDownload.ResolveVersionedPath(apkPath, "../Wasel.apk"));
        Assert.Null(AppDownload.ResolveVersionedPath(apkPath, "wasel.apk"));
        Assert.Null(AppDownload.ResolveVersionedPath(apkPath, null));
    }

    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static SaveAppReleaseManifestCommand CiCommand(
        string? signature = null,
        bool paused = false,
        int rollout = 100,
        string downloadUrl =
            "https://wasel.orderly365.top/download/wasel-1.0.1-2-aaaaaaaaaaaa.apk") => new(
        AppReleaseChannels.Stable, AppReleasePlatforms.Android,
        SchemaVersion: 1, ManifestSeq: 1, VersionCode: 2,
        VersionName: "1.0.1", MinSupportedVersionCode: 1,
        Urgency: AppReleaseUrgencies.Optional, ForceFromUtc: null,
        ForceReasonCategory: null, DownloadUrl: downloadUrl,
        FileSizeBytes: 10_000_000, Sha256: Sha,
        SigningCertSha256: CertSha,
        PublishedAtUtc: DateTime.UtcNow.AddHours(-1),
        ReleaseNotesAr: "إصلاحات وتحسينات.", ReleaseNotesEn: null,
        RolloutPercent: rollout, MessageAr: null,
        CriticalReasonAr: null,
        SupportUrl: "https://wasel.orderly365.top",
        MinAndroidApi: 26, Abi: "arm64-v8a", ExpiresAtUtc: null,
        Signature: signature,
        KeyId: signature is null ? null : "wasel-release-1",
        Paused: paused,
        Reason: "نشر إصدار 1.0.1 (2) من GitHub Actions",
        ActorId: ManifestPublishToken.CiActorId,
        ActorSource: ManifestPublishToken.CiActorSource);

    [Fact]
    public async Task Ci_publish_saves_signed_manifest_with_known_audit_actor()
    {
        await using var context = NewContext();
        var handler = new SaveAppReleaseManifestCommandHandler(
            new AppReleaseRepository(context));

        var result = await handler.Handle(
            CiCommand(signature: FakeSignature), default);

        Assert.True(result.IsSuccess);
        Assert.True(result.Data!.IsSigned);
        var log = await context.AppReleaseManifestChangeLogs.SingleAsync();
        Assert.Equal("CreatedByCiPublish", log.Action);
        Assert.Equal(ManifestPublishToken.CiActorId, log.ActorId);
        Assert.Contains("GitHub Actions", log.Reason);
        Assert.NotNull(log.AfterJson);
    }

    [Fact]
    public async Task Ci_publish_cannot_save_unsigned_draft_or_pause()
    {
        await using var context = NewContext();
        var handler = new SaveAppReleaseManifestCommandHandler(
            new AppReleaseRepository(context));

        Assert.False((await handler.Handle(CiCommand(), default)).IsSuccess);
        Assert.False((await handler.Handle(
            CiCommand(signature: FakeSignature, paused: true), default)).IsSuccess);
        Assert.Empty(await context.AppReleaseManifests.ToListAsync());
        Assert.Empty(await context.AppReleaseManifestChangeLogs.ToListAsync());
    }

    [Fact]
    public async Task Ci_publish_still_rejects_illogical_manifest()
    {
        await using var context = NewContext();
        var handler = new SaveAppReleaseManifestCommandHandler(
            new AppReleaseRepository(context));

        // تدرج بره 0-100 ورابط تنزيل بره نطاق واصل: قواعد البيان
        // نفسها سارية على مسار CI، الاعتماد مش تجاوز للتحقق.
        Assert.False((await handler.Handle(
            CiCommand(signature: FakeSignature, rollout: 101), default)).IsSuccess);
        Assert.False((await handler.Handle(
            CiCommand(
                signature: FakeSignature,
                downloadUrl: "https://example.com/wasel-1.0.1-2-aaaaaaaaaaaa.apk"),
            default)).IsSuccess);
        Assert.Empty(await context.AppReleaseManifests.ToListAsync());
    }
}
