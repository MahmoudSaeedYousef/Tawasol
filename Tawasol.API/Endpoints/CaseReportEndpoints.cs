using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.CaseReports;

namespace Tawasol.API.Endpoints;

// فورم «بلّغ عن حالة»: خطوة واحدة من غير حساب ولا صور
public record SubmitCaseReportRequest(
    string? FamilyName,
    string? ContactPhone,
    string? Area,
    string? NeedSummary,
    bool FamilyConsent);

// تغيير حالة بلاغ عند الحكيم: New / Contacted / Done
public record UpdateCaseReportStatusRequest(string? Status);

// مفتاح استقبال البلاغات عند الحكيم
public record CaseReportsSettingsRequest(bool CaseReportsEnabled);

public static class CaseReportEndpoints
{
    public static void MapCaseReportEndpoints(this IEndpointRouteBuilder app)
    {
        // إرسال بلاغ: عام للزائر والمسجل. النجاح 201 بجسم
        // { received: true } بس — من غير id ولا كود متابعة،
        // لأن البلاغ مش حالة ومفيش متابعة له. القفل 403 والحد
        // 429 والتحقق 400، وكلها برسالة عربية في شكل Result.
        // الحدود نفسها بتتحسب من البلاغات المحفوظة في الـhandler
        // (نفس الرقم 3 في 30 يوم، ونفس العنوان بهاشه 5 في اليوم)
        // فمفيش سياسة rate-limit منفصلة هنا.
        app.MapPost("/api/case-reports", async (
            [FromBody] SubmitCaseReportRequest body,
            HttpContext http, ISender mediator, CancellationToken ct) =>
        {
            // هاش عنوان الشبكة بس (نفس GuestFingerprint)، العنوان
            // الخام عمره ما بيتخزن ولا بيظهر
            var ipHash = GuestFingerprint.Compute(
                http.Connection.RemoteIpAddress?.ToString(), deviceId: null);

            var result = await mediator.Send(new SubmitCaseReportCommand(
                body.FamilyName, body.ContactPhone, body.Area,
                body.NeedSummary, body.FamilyConsent, ipHash), ct);

            if (result.IsSuccess)
                return Results.Json(result.Data, statusCode: StatusCodes.Status201Created);

            return result.Code switch
            {
                SubmitCaseReportCommandHandler.Disabled =>
                    Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
                SubmitCaseReportCommandHandler.LimitReached =>
                    Results.Json(result, statusCode: StatusCodes.Status429TooManyRequests),
                _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
            };
        })
        .AllowAnonymous()
        .WithName("SubmitCaseReport");

        // إدارة البلاغات للحكيم بس: الباحث والعادي والزائر ممنوعين
        var admin = app.MapGroup("/api/admin/case-reports")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Hakim" });

        // قايمة الأحدث أولاً، و?status=New|Contacted|Done للفلترة
        admin.MapGet("", async (
            string? status, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetCaseReportsQuery(status, user.IsInRole("Hakim")), ct);
            return result.IsSuccess
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodes.Status400BadRequest);
        })
        .WithName("GetCaseReports");

        // عدّاد البلاغات الجديدة جوه التطبيق: { count } بس،
        // ومفيش إشعار فوري مع كل بلاغ
        admin.MapGet("/new-count", async (
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetCaseReportNewCountQuery(user.IsInRole("Hakim")), ct);
            return result.IsSuccess
                ? Results.Ok(result.Data)
                : Results.Json(result, statusCode: StatusCodes.Status403Forbidden);
        })
        .WithName("GetCaseReportNewCount");

        admin.MapPatch("/{id:guid}/status", async (
            Guid id, [FromBody] UpdateCaseReportStatusRequest body,
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdateCaseReportStatusCommand(
                id, body.Status, user.IsInRole("Hakim")), ct);
            if (result.IsSuccess)
                return Results.Ok(result);

            return result.Code switch
            {
                CaseReportAdminHandlers.NotFound =>
                    Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                CaseReportAdminHandlers.InvalidStatus =>
                    Results.Json(result, statusCode: StatusCodes.Status400BadRequest),
                _ => Results.Json(result, statusCode: StatusCodes.Status403Forbidden)
            };
        })
        .WithName("UpdateCaseReportStatus");

        // مفتاح قفل/فتح استقبال البلاغات عند الحكيم، بنمط مفاتيح
        // الإعدادات الحالية. الحالة بتظهر كمان في الإعدادات العامة
        // (caseReportsEnabled) عشان العملاء يخفوا المدخل وقت القفل
        app.MapGet("/api/admin/settings/case-reports",
            [Authorize(Roles = "Hakim")] async (
                ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
            {
                var result = await mediator.Send(
                    new GetCaseReportsSettingsQuery(user.IsInRole("Hakim")), ct);
                return result.IsSuccess
                    ? Results.Ok(result)
                    : Results.Json(result, statusCode: StatusCodes.Status403Forbidden);
            })
            .WithName("GetCaseReportsSettings");

        app.MapPut("/api/admin/settings/case-reports",
            [Authorize(Roles = "Hakim")] async (
                [FromBody] CaseReportsSettingsRequest body,
                ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
            {
                if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
                    return Results.Forbid();

                var result = await mediator.Send(new SetCaseReportsEnabledCommand(
                    body.CaseReportsEnabled, actorId, user.IsInRole("Hakim")), ct);
                return result.IsSuccess
                    ? Results.Ok(result)
                    : Results.Json(result, statusCode: StatusCodes.Status403Forbidden);
            })
            .WithName("SetCaseReportsEnabled");
    }
}
