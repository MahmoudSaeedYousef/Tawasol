using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.AppReleases;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Admin.Commands.SaveAppReleaseManifest;
using Tawasol.Application.Features.Admin.Commands.UpdateAppReleaseOperations;
using Tawasol.Application.Features.Admin.Queries.GetAdminAppReleaseManifest;
using Tawasol.Application.Features.Admin.Queries.GetAppClientVersionStats;
using Tawasol.Application.Features.Admin.Queries.GetAppReleaseChangeLogs;
using Tawasol.Application.Features.AppReleases.Queries.GetAppReleaseManifest;

namespace Tawasol.API.Endpoints;

// جسم حفظ بيان إصدار من الحكيم. الحقول الموقّعة كما في البيان،
// وReason سبب التغيير لسجل التدقيق.
public record SaveAppReleaseManifestRequest(
    int SchemaVersion,
    long ManifestSeq,
    int VersionCode,
    string VersionName,
    int MinSupportedVersionCode,
    string Urgency,
    DateTime? ForceFromUtc,
    string? ForceReasonCategory,
    string DownloadUrl,
    long FileSizeBytes,
    string Sha256,
    string SigningCertSha256,
    DateTime PublishedAtUtc,
    string ReleaseNotesAr,
    string? ReleaseNotesEn,
    int RolloutPercent,
    string? MessageAr,
    string? CriticalReasonAr,
    string? SupportUrl,
    int? MinAndroidApi,
    string? Abi,
    DateTime? ExpiresAtUtc,
    string? Signature,
    string? KeyId,
    bool Paused,
    string Reason);

// تحديث تشغيلي من الحكيم: إيقاف وتدرج ودرجة إلزام تشغيلية.
// Urgency اختيارية وnull معناها بلا تغيير للدرجة، وForceFromUtc
// مهلتها (أو تحديث مهلة الدرجة الحالية لو وصلت لوحدها). رفع
// الدرجة لإجباري من قيمة أقل بلا Reason مكتوب بيترفض 400.
public record UpdateAppReleaseOperationsRequest(
    bool Paused,
    int? EffectiveRolloutPercent,
    string Reason,
    string? Urgency = null,
    DateTime? ForceFromUtc = null);

public static class AppReleaseEndpoints
{
    // هيدر رقم إصدار العميل اللي التطبيق بيبعته مع فحص البيان.
    // بيتعدّ مجمّعًا باليوم من غير أي معرّف مستخدم أو جهاز.
    public const string ClientVersionCodeHeader = "X-App-Version-Code";

    public static void MapAppReleaseEndpoints(this IEndpointRouteBuilder app)
    {
        // البيان العام: بلا auth ومحدود المعدل، وبيتنشر الموقّع بس.
        // ETag قوي وno-cache عشان الإيقاف يوصل عند الفحص اللي بعده،
        // و304 لو البيان ما اتغيّرش.
        app.MapGet("/api/app-releases/{channel}/{platform}/manifest", async (
            string channel, string platform, HttpContext http,
            ISender mediator, CancellationToken ct) =>
        {
            int? clientVersionCode = int.TryParse(
                http.Request.Headers[ClientVersionCodeHeader].FirstOrDefault(),
                out var parsed)
                ? parsed
                : null;

            var result = await mediator.Send(
                new GetAppReleaseManifestQuery(channel, platform, clientVersionCode), ct);
            if (!result.IsSuccess || result.Data is null)
                return Results.Json(result, statusCode: StatusCodes.Status404NotFound);

            http.Response.Headers.ETag = result.Data.ETag;
            http.Response.Headers.CacheControl = "no-cache";
            if (IfNoneMatchMatches(
                    http.Request.Headers.IfNoneMatch.ToString(), result.Data.ETag))
                return Results.StatusCode(StatusCodes.Status304NotModified);

            return Results.Ok(result);
        })
        .AllowAnonymous()
        .RequireRateLimiting("public-read")
        .WithName("GetAppReleaseManifest");

        // إدارة البيان للحكيم بس: قراءة المسودة، حفظ/استبدال، إيقاف
        // وتدرج فعّال، سجل التدقيق، وانتشار نسخ العملاء.
        var admin = app.MapGroup("/api/admin/app-releases")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Hakim" });

        admin.MapGet("/{channel}/{platform}", async (
            string channel, string platform, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetAdminAppReleaseManifestQuery(channel, platform), ct);
            return result.IsSuccess
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodes.Status404NotFound);
        })
        .WithName("GetAdminAppReleaseManifest");

        // حفظ/تفعيل البيان: الحكيم بنفسه، أو اعتماد خدمة CI
        // المقيّد (Bearer) اللي workflow النشر بيستخدمه لتفعيل
        // البيان الموقّع أخيرًا — ممنوع توكن الحكيم الشخصي في CI.
        // الاعتماد صلاحيته الحفظ ده بس، وقيوده (موقّع، بلا إيقاف)
        // مفروضة في الـhandler كمان. باقي الإدارة فوق للحكيم فقط.
        app.MapPut("/api/admin/app-releases/{channel}/{platform}", async (
            string channel, string platform,
            [FromBody] SaveAppReleaseManifestRequest body,
            HttpContext http, ClaimsPrincipal user,
            IConfiguration configuration, ISender mediator, CancellationToken ct) =>
        {
            Guid actorId;
            string? actorSource = null;
            if (user.IsInRole("Hakim")
                && Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var hakimId))
            {
                actorId = hakimId;
            }
            else
            {
                var configuredHash = configuration[ManifestPublishToken.ConfigKey];
                if (!ManifestPublishToken.IsConfigured(configuredHash))
                    return Results.Json(
                        Result.Failure(
                            "اعتماد نشر بيان الإصدار مش مهيأ على السيرفر.",
                            "النشر غير مهيأ"),
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                if (!ManifestPublishToken.IsValid(
                        BearerToken(http), configuredHash))
                    return Results.Json(
                        Result.Failure(
                            "اعتماد نشر بيان الإصدار غير صالح.",
                            "غير مصرح"),
                        statusCode: StatusCodes.Status401Unauthorized);
                actorId = ManifestPublishToken.CiActorId;
                actorSource = ManifestPublishToken.CiActorSource;
            }

            var result = await mediator.Send(new SaveAppReleaseManifestCommand(
                channel, platform, body.SchemaVersion, body.ManifestSeq,
                body.VersionCode, body.VersionName, body.MinSupportedVersionCode,
                body.Urgency, body.ForceFromUtc, body.ForceReasonCategory,
                body.DownloadUrl, body.FileSizeBytes, body.Sha256,
                body.SigningCertSha256, body.PublishedAtUtc, body.ReleaseNotesAr,
                body.ReleaseNotesEn, body.RolloutPercent, body.MessageAr,
                body.CriticalReasonAr, body.SupportUrl, body.MinAndroidApi,
                body.Abi, body.ExpiresAtUtc, body.Signature, body.KeyId,
                body.Paused, body.Reason, actorId, actorSource), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .AllowAnonymous()
        .RequireRateLimiting("manifest-publish")
        .WithName("SaveAppReleaseManifest");

        admin.MapPatch("/{channel}/{platform}/operations", async (
            string channel, string platform,
            [FromBody] UpdateAppReleaseOperationsRequest body,
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
                return Results.Forbid();

            var result = await mediator.Send(new UpdateAppReleaseOperationsCommand(
                channel, platform, body.Paused, body.EffectiveRolloutPercent,
                body.Reason, actorId, body.Urgency, body.ForceFromUtc), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("UpdateAppReleaseOperations");

        admin.MapGet("/{channel}/{platform}/change-logs", async (
            string channel, string platform, int? take,
            ISender mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(
                new GetAppReleaseChangeLogsQuery(channel, platform, take ?? 100), ct)))
            .WithName("GetAppReleaseChangeLogs");

        admin.MapGet("/client-versions", async (
            string? channel, string? platform, int? days,
            ISender mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetAppClientVersionStatsQuery(
                channel ?? "stable", platform ?? "android", days ?? 30), ct)))
            .WithName("GetAppClientVersionStats");
    }

    private static string? BearerToken(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        return header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? header[prefix.Length..].Trim()
            : null;
    }

    private static bool IfNoneMatchMatches(string? header, string etag)
    {
        if (string.IsNullOrWhiteSpace(header))
            return false;
        foreach (var candidate in header.Split(','))
        {
            var value = candidate.Trim();
            if (value == "*")
                return true;
            if (value.StartsWith("W/", StringComparison.Ordinal))
                value = value[2..].Trim();
            if (value.Equals(etag, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
