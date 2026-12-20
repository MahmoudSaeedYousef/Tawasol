using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Features.Admin.Commands.SaveAppReleaseManifest;
using Tawasol.Application.Features.Admin.Commands.UpdateAppReleaseOperations;
using Tawasol.Application.Features.Admin.Queries.GetAdminAppReleaseManifest;
using Tawasol.Application.Features.Admin.Queries.GetAppReleaseChangeLogs;
using Tawasol.Application.Features.AppReleases.Queries.GetAppReleaseManifest;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// تحكم الحكيم في درجة إلزام التحديث من الإدارة (قرار محمود
// 2026-12-20، الحل الوسط): درجة تشغيلية بره التوقيع، رفعها
// لإجباري بسبب مكتوب، الفعالة هي الأعلى بينها وبين الموقّعة،
// كل تغيير في سجل التغييرات بالفاعل والسبب وقبل/بعد، والإيقاف
// المؤقت زر طوارئ يلغي أي إجبار فورًا. القيم أمثلة تجريبية
// والتوقيع شكلي لاختبار العقد لا مفتاح حقيقي.
public class AppReleaseOperationalUrgencyTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly string FakeSignature =
        Convert.ToBase64String(new byte[64]);
    private const string Sha =
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string CertSha =
        "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private static readonly DateTime Published = DateTime.UtcNow.AddHours(-1);

    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static SaveAppReleaseManifestCommand SignedCommand(
        long seq = 1,
        string urgency = AppReleaseUrgencies.Optional,
        DateTime? forceFrom = null,
        string? forceReason = null,
        string? criticalReason = null,
        bool signed = true,
        string? keyId = "k1") => new(
        AppReleaseChannels.Stable, AppReleasePlatforms.Android,
        SchemaVersion: 1, ManifestSeq: seq, VersionCode: 2,
        VersionName: "1.0.1", MinSupportedVersionCode: 1,
        Urgency: urgency, ForceFromUtc: forceFrom,
        ForceReasonCategory: forceReason,
        DownloadUrl: "https://wasel.orderly365.top/download/wasel-1.0.1-2.apk",
        FileSizeBytes: 10_000_000, Sha256: Sha,
        SigningCertSha256: CertSha,
        PublishedAtUtc: Published,
        ReleaseNotesAr: "إصلاحات وتحسينات.", ReleaseNotesEn: null,
        RolloutPercent: 100, MessageAr: null,
        CriticalReasonAr: criticalReason,
        SupportUrl: "https://wasel.orderly365.top",
        MinAndroidApi: 26, Abi: "arm64-v8a", ExpiresAtUtc: null,
        Signature: signed ? FakeSignature : null, KeyId: keyId, Paused: false,
        Reason: "نشر بيان تجريبي", ActorId: Actor);

    private static UpdateAppReleaseOperationsCommand Operations(
        bool paused = false,
        string reason = "قرار من الحكيم",
        string? urgency = null,
        DateTime? forceFromUtc = null) => new(
        "stable", "android", Paused: paused, EffectiveRolloutPercent: null,
        Reason: reason, ActorId: Actor,
        Urgency: urgency, ForceFromUtc: forceFromUtc);

    [Fact]
    public async Task Defaults_are_null_and_effective_is_the_signed_urgency()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var get = new GetAppReleaseManifestQueryHandler(repository);

        Assert.True((await save.Handle(SignedCommand(), default)).IsSuccess);
        var published = await get.Handle(
            new GetAppReleaseManifestQuery("stable", "android"), default);

        Assert.True(published.IsSuccess);
        Assert.Null(published.Data!.OperationalUrgency);
        Assert.Null(published.Data.OperationalForceFromUtc);
        Assert.Null(published.Data.OperationalForceReasonCategory);
        Assert.Equal(AppReleaseUrgencies.Optional, published.Data.SignedUrgency);
        Assert.Equal(AppReleaseUrgencies.Optional, published.Data.EffectiveUrgency);
        Assert.Null(published.Data.EffectiveForceFromUtc);
        Assert.Equal(1, published.Data.MinSupportedVersionCode);
    }

    [Fact]
    public async Task Hakim_raises_and_lowers_operational_urgency_without_touching_signature()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);
        var admin = new GetAdminAppReleaseManifestQueryHandler(repository);
        var get = new GetAppReleaseManifestQueryHandler(repository);

        var signed = await save.Handle(SignedCommand(), default);
        Assert.True(signed.IsSuccess);

        var forceFrom = DateTime.UtcNow.AddDays(3);
        var raised = await operations.Handle(Operations(
            reason: "ثغرة أمنية في النسخة القديمة",
            urgency: AppReleaseUrgencies.Forced, forceFromUtc: forceFrom), default);
        Assert.True(raised.IsSuccess);
        Assert.Equal(AppReleaseUrgencies.Forced, raised.Data!.OperationalUrgency);
        Assert.Equal(forceFrom, raised.Data.OperationalForceFromUtc);
        Assert.Equal(AppReleaseUrgencies.Optional, raised.Data.SignedUrgency);
        Assert.Equal(AppReleaseUrgencies.Forced, raised.Data.EffectiveUrgency);
        Assert.Equal(forceFrom, raised.Data.EffectiveForceFromUtc);
        // الحمولة الموقّعة زي ما هي، والـETag اتغيّر عشان الدرجة توصل.
        Assert.Equal(signed.Data!.SignedPayload, raised.Data.SignedPayload);
        Assert.NotEqual(signed.Data.ETag, raised.Data.ETag);

        // نموذج الإدارة والبيان العام شايفين نفس الدرجات.
        var adminView = await admin.Handle(
            new GetAdminAppReleaseManifestQuery("stable", "android"), default);
        Assert.Equal(AppReleaseUrgencies.Forced, adminView.Data!.OperationalUrgency);
        Assert.Equal(AppReleaseUrgencies.Forced, adminView.Data.EffectiveUrgency);
        var publicView = await get.Handle(
            new GetAppReleaseManifestQuery("stable", "android"), default);
        Assert.Equal(AppReleaseUrgencies.Forced, publicView.Data!.EffectiveUrgency);

        // خفض الدرجة يرجّع الفعالة للموقّعة ويمسح المهلة.
        var lowered = await operations.Handle(Operations(
            reason: "الثغرة اتعالجت من السيرفر",
            urgency: AppReleaseUrgencies.Optional), default);
        Assert.True(lowered.IsSuccess);
        Assert.Equal(AppReleaseUrgencies.Optional, lowered.Data!.OperationalUrgency);
        Assert.Null(lowered.Data.OperationalForceFromUtc);
        Assert.Equal(AppReleaseUrgencies.Optional, lowered.Data.EffectiveUrgency);
        Assert.Null(lowered.Data.EffectiveForceFromUtc);

        // تحديث بلا درجة (إيقاف/تدرج بس) ما يمسش الدرجة التشغيلية.
        var untouched = await operations.Handle(
            Operations(reason: "مراجعة عادية"), default);
        Assert.True(untouched.IsSuccess);
        Assert.Equal(AppReleaseUrgencies.Optional, untouched.Data!.OperationalUrgency);
    }

    [Fact]
    public async Task Raising_to_forced_without_a_written_reason_is_rejected()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);
        var logs = new GetAppReleaseChangeLogsQueryHandler(repository);

        Assert.True((await save.Handle(SignedCommand(), default)).IsSuccess);

        var rejected = await operations.Handle(Operations(
            reason: "   ", urgency: AppReleaseUrgencies.Forced), default);
        Assert.False(rejected.IsSuccess);

        // الدرجة ما اتغيّرتش، ومفيش سجل تغيير لرفض ما حصلش.
        var manifest = await repository.GetAsync("stable", "android");
        Assert.Null(manifest!.OperationalUrgency);
        var result = await logs.Handle(
            new GetAppReleaseChangeLogsQuery("stable", "android"), default);
        Assert.Single(result.Data!);
    }

    [Fact]
    public async Task Every_urgency_change_is_logged_with_actor_reason_and_before_after()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);
        var logs = new GetAppReleaseChangeLogsQueryHandler(repository);

        await save.Handle(SignedCommand(), default);
        await operations.Handle(Operations(
            reason: "توافق النسخة القديمة هيقف",
            urgency: AppReleaseUrgencies.Urgent,
            forceFromUtc: DateTime.UtcNow.AddDays(7)), default);
        await operations.Handle(Operations(
            reason: "الموعد اتقدّم بقرار الحكيم",
            urgency: AppReleaseUrgencies.Forced), default);

        var result = await logs.Handle(
            new GetAppReleaseChangeLogsQuery("stable", "android"), default);
        Assert.True(result.IsSuccess);
        // الأحدث الأول: رفع لإجباري، قبله رفع لمُلحّ، قبله إنشاء البيان.
        var forcedLog = result.Data![0];
        Assert.Equal(Actor, forcedLog.ActorId);
        Assert.Equal("الموعد اتقدّم بقرار الحكيم", forcedLog.Reason);
        Assert.Contains(
            "\"OperationalUrgency\":\"urgent\"", forcedLog.BeforeJson!);
        Assert.Contains(
            "\"OperationalUrgency\":\"forced\"", forcedLog.AfterJson);
        var urgentLog = result.Data[1];
        Assert.Equal(Actor, urgentLog.ActorId);
        Assert.Contains(
            "\"OperationalUrgency\":null", urgentLog.BeforeJson!);
        Assert.Contains(
            "\"OperationalUrgency\":\"urgent\"", urgentLog.AfterJson);
    }

    [Fact]
    public async Task Effective_urgency_is_the_higher_of_signed_and_operational()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);

        // موقّع مُلحّ بموعد بعد 7 أيام.
        var signedForceFrom = DateTime.UtcNow.AddDays(7);
        Assert.True((await save.Handle(SignedCommand(
            urgency: AppReleaseUrgencies.Urgent,
            forceFrom: signedForceFrom,
            forceReason: AppReleaseForceReasons.Compatibility), default)).IsSuccess);

        // تشغيلي أقل ما يخفّضش الموقّع.
        var lower = await operations.Handle(Operations(
            urgency: AppReleaseUrgencies.Optional), default);
        Assert.Equal(AppReleaseUrgencies.Urgent, lower.Data!.EffectiveUrgency);
        Assert.Equal(signedForceFrom, lower.Data.EffectiveForceFromUtc);

        // تساوي الدرجتين: المهلة الأقرب هي الفعالة.
        var sooner = DateTime.UtcNow.AddDays(2);
        var equal = await operations.Handle(Operations(
            urgency: AppReleaseUrgencies.Urgent, forceFromUtc: sooner), default);
        Assert.Equal(AppReleaseUrgencies.Urgent, equal.Data!.EffectiveUrgency);
        Assert.Equal(sooner, equal.Data.EffectiveForceFromUtc);

        // مهلة لوحدها تحدّث مهلة الدرجة الحالية من غير ما تغيّرها.
        var later = DateTime.UtcNow.AddDays(10);
        var deadlineOnly = await operations.Handle(
            Operations(forceFromUtc: later), default);
        Assert.True(deadlineOnly.IsSuccess);
        Assert.Equal(AppReleaseUrgencies.Urgent, deadlineOnly.Data!.OperationalUrgency);
        Assert.Equal(later, deadlineOnly.Data.OperationalForceFromUtc);
        // التساوي لسه: الأقرب بين الموقّعة والتشغيلية.
        Assert.Equal(signedForceFrom, deadlineOnly.Data.EffectiveForceFromUtc);

        // تشغيلي أعلى: درجته ومهلته هما الفعالين.
        var forcedFrom = DateTime.UtcNow.AddDays(1);
        var higher = await operations.Handle(Operations(
            reason: "سبب أمني عاجل",
            urgency: AppReleaseUrgencies.Forced, forceFromUtc: forcedFrom), default);
        Assert.Equal(AppReleaseUrgencies.Forced, higher.Data!.EffectiveUrgency);
        Assert.Equal(forcedFrom, higher.Data.EffectiveForceFromUtc);
    }

    [Fact]
    public async Task Pause_cancels_any_forcing_immediately_and_keeps_the_degree()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);
        var get = new GetAppReleaseManifestQueryHandler(repository);

        var signed = await save.Handle(SignedCommand(), default);
        await operations.Handle(Operations(
            reason: "سبب أمني عاجل", urgency: AppReleaseUrgencies.Forced), default);

        // زر الطوارئ: إيقاف مؤقت بلا تغيير درجة. البيان العام
        // يوصل بـPaused، والتطبيق يلغي أي إجبار على أساسه فورًا،
        // والدرجة محفوظة لما العرض يرجع.
        var paused = await operations.Handle(Operations(
            paused: true, reason: "عيب ظهر في الإصدار، إيقاف طارئ"), default);
        Assert.True(paused.IsSuccess);
        Assert.True(paused.Data!.Paused);
        Assert.Equal(AppReleaseUrgencies.Forced, paused.Data.OperationalUrgency);
        Assert.Equal(signed.Data!.SignedPayload, paused.Data.SignedPayload);
        Assert.NotEqual(signed.Data.ETag, paused.Data.ETag);

        var publicView = await get.Handle(
            new GetAppReleaseManifestQuery("stable", "android"), default);
        Assert.True(publicView.Data!.Paused);
    }

    [Fact]
    public async Task Unknown_urgency_and_optional_with_deadline_are_rejected()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);

        Assert.True((await save.Handle(SignedCommand(), default)).IsSuccess);
        Assert.False((await operations.Handle(
            Operations(urgency: "critical"), default)).IsSuccess);
        Assert.False((await operations.Handle(Operations(
            urgency: AppReleaseUrgencies.Optional,
            forceFromUtc: DateTime.UtcNow.AddDays(1)), default)).IsSuccess);
        // مهلة لوحدها بلا درجة مُلحّة أو إجبارية حالية تترفض.
        Assert.False((await operations.Handle(Operations(
            forceFromUtc: DateTime.UtcNow.AddDays(1)), default)).IsSuccess);
    }

    [Fact]
    public async Task New_manifest_resets_operational_urgency_but_signing_draft_keeps_it()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);

        // مسودة بلا توقيع، الحكيم يضبط درجتها، وبعدين يوقّعها
        // بنفس الرقم التسلسلي: الدرجة ما تتمسحش.
        Assert.True((await save.Handle(
            SignedCommand(signed: false), default)).IsSuccess);
        await operations.Handle(Operations(
            reason: "إجبار من أول نشر", urgency: AppReleaseUrgencies.Forced), default);
        var signedDraft = await save.Handle(SignedCommand(), default);
        Assert.True(signedDraft.IsSuccess);
        Assert.Equal(
            AppReleaseUrgencies.Forced, signedDraft.Data!.OperationalUrgency);

        // بيان جديد برقم أكبر: تجاوز البيان القديم ما يتنقلش له.
        var replaced = await save.Handle(SignedCommand(seq: 2), default);
        Assert.True(replaced.IsSuccess);
        Assert.Null(replaced.Data!.OperationalUrgency);
        Assert.Null(replaced.Data.OperationalForceFromUtc);
        Assert.Equal(AppReleaseUrgencies.Optional, replaced.Data.EffectiveUrgency);
    }

    [Fact]
    public async Task Public_json_uses_the_agreed_field_names()
    {
        await using var context = NewContext();
        var repository = new AppReleaseRepository(context);
        var save = new SaveAppReleaseManifestCommandHandler(repository);
        var operations = new UpdateAppReleaseOperationsCommandHandler(repository);

        await save.Handle(SignedCommand(), default);
        var raised = await operations.Handle(Operations(
            reason: "سبب أمني عاجل",
            urgency: AppReleaseUrgencies.Forced,
            forceFromUtc: DateTime.UtcNow.AddDays(1)), default);

        // نفس إعدادات JSON الويب الافتراضية في ASP.NET.
        var json = JsonSerializer.Serialize(
            raised.Data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"operationalUrgency\":\"forced\"", json);
        Assert.Contains("\"operationalForceFromUtc\":", json);
        Assert.Contains("\"operationalForceReasonCategory\":null", json);
        Assert.Contains("\"signedUrgency\":\"optional\"", json);
        Assert.Contains("\"effectiveUrgency\":\"forced\"", json);
        Assert.Contains("\"effectiveForceFromUtc\":", json);
        Assert.Contains("\"minSupportedVersionCode\":1", json);
    }
}
