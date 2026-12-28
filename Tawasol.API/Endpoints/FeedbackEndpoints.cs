using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Feedback.Admin;
using Tawasol.Application.Features.Feedback.SubmitFeedback;

namespace Tawasol.API.Endpoints;

// جسم إرسال «شكوى أو اقتراح»: النوع من قيم العقد
// (DonationProblem / CaseNote / Suggestion / Other)، والرسالة
// إلزامية، ورقم التواصل وكود متابعة التبرع اختياريين.
public record SubmitFeedbackRequest(
    string? Type, string? Message, string? ContactPhone, string? DonationTrackingCode);

// جسم تغيير حالة رسالة عند الحكيم: New / Seen / Done
public record UpdateFeedbackStatusRequest(string? Status);

public static class FeedbackEndpoints
{
    public static void MapFeedbackEndpoints(this IEndpointRouteBuilder app)
    {
        // إرسال عام للزائر والمستخدم العادي، والمجهول مسموح.
        // النجاح 201 { received: true } بس: مفيش id ولا كود
        // متابعة للرسالة ولا وعد برد. الاستقبال المقفول عند
        // الحكيم 403، وحد الإزعاج 429 مع Retry-After، وباقي
        // المدخلات الغلط 400، وكلها برسالة عربية هادية.
        app.MapPost("/api/feedback", async (
                [FromBody] SubmitFeedbackRequest body,
                HttpContext http, ISender mediator, CancellationToken ct) =>
            {
                var result = await mediator.Send(new SubmitFeedbackCommand(
                    body.Type, body.Message, body.ContactPhone,
                    body.DonationTrackingCode,
                    http.Connection.RemoteIpAddress?.ToString()), ct);

                if (result.IsSuccess)
                    return Results.Json(
                        new { Received = true },
                        statusCode: StatusCodes.Status201Created);

                if (result.Errors?.FirstOrDefault() == SubmitFeedbackCommandHandler.RateLimited
                    && result.RetryAfterSeconds is { } retryAfterSeconds)
                    http.Response.Headers.RetryAfter =
                        Math.Max(1, retryAfterSeconds).ToString();

                return result.Errors?.FirstOrDefault() switch
                {
                    SubmitFeedbackCommandHandler.Disabled =>
                        Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
                    SubmitFeedbackCommandHandler.RateLimited =>
                        Results.Json(result, statusCode: StatusCodes.Status429TooManyRequests),
                    _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
                };
            })
            .AllowAnonymous()
            .RequireRateLimiting("feedback")
            .WithName("SubmitFeedback");

        // قائمة الحكيم بس: الرسائل حساسة وما بتتنشرش ولا بتظهر
        // لغيره. الأحدث الأول، وفلترة اختيارية بالحالة و/أو النوع.
        var admin = app.MapGroup("/api/admin/feedback")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Hakim" });

        admin.MapGet("", async (
            string? status, string? type,
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetAdminFeedbackQuery(status, type, user.IsInRole("Hakim")), ct);
            return result.IsSuccess
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodeFor(result));
        })
        .WithName("GetAdminFeedback");

        // عدّاد الرسائل الجديدة جوه التطبيق، من غير إشعار فوري
        admin.MapGet("/new-count", async (
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetFeedbackNewCountQuery(user.IsInRole("Hakim")), ct);
            return result.IsSuccess
                ? Results.Ok(new { Count = result.Data })
                : Results.Json(result, statusCode: StatusCodeFor(result));
        })
        .WithName("GetFeedbackNewCount");

        admin.MapPatch("/{id:guid}/status", async (
            Guid id, [FromBody] UpdateFeedbackStatusRequest body,
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
                return Results.Forbid();

            var result = await mediator.Send(new UpdateFeedbackStatusCommand(
                id, body.Status, actorId, user.IsInRole("Hakim")), ct);
            return result.IsSuccess
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodeFor(result));
        })
        .WithName("UpdateFeedbackStatus");
    }

    private static int StatusCodeFor<T>(Result<T> result) =>
        result.Errors?.FirstOrDefault() switch
        {
            AdminFeedbackHandler.Forbidden => StatusCodes.Status403Forbidden,
            AdminFeedbackHandler.NotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };
}
