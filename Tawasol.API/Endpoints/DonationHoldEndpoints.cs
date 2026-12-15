using System.Security.Claims;
using MediatR;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Donations.Holds;

namespace Tawasol.API.Endpoints;

// جسم إنشاء حجز مبلغ: المبلغ وقناة الدفع المختارة قبل التحويل
public record CreateDonationHoldRequest(decimal Amount, Guid? TransferMethodId);

public static class DonationHoldEndpoints
{
    // عقد حجز مبلغ التبرع مع الموبايل:
    // POST   /api/cases/{caseId}/donation-holds            {amount, transferMethodId}
    // POST   /api/cases/{caseId}/donation-holds/{holdId}/heartbeat
    // DELETE /api/cases/{caseId}/donation-holds/{holdId}
    // GET    /api/cases/{caseId}/donation-presence
    // الردود الناجحة هي الحقول نفسها من غير غلاف، والأخطاء
    // {code, message, presence?} والحضور دايماً مجهول أعداداً بس.
    // المسجل بتوكنه، والضيف بالهيدر X-Device-Id (إجباري للحجز)
    // وبصمة عنوانه/جهازه زي تبرع الضيف بالحرف.
    public static void MapDonationHoldEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{caseId:guid}");

        group.MapPost("/donation-holds", async (
                Guid caseId, CreateDonationHoldRequest body, HttpRequest request,
                HttpContext http, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
            {
                var identity = Identity(http, user);
                if (identity is null)
                    return Results.Unauthorized();

                var result = await mediator.Send(new CreateDonationHoldCommand(
                    caseId, body.Amount, body.TransferMethodId,
                    identity.Value.DonorId, identity.Value.Fingerprint, identity.Value.DeviceHash,
                    IsHakim(user),
                    request.Headers["Idempotency-Key"].FirstOrDefault()), ct);

                return Respond(result);
            })
            .AllowAnonymous()
            .RequireRateLimiting("donation-hold")
            .DisableAntiforgery()
            .WithName("CreateDonationHold");

        group.MapPost("/donation-holds/{holdId:guid}/heartbeat", async (
                Guid caseId, Guid holdId, HttpContext http, ClaimsPrincipal user,
                ISender mediator, CancellationToken ct) =>
            {
                var identity = Identity(http, user);
                if (identity is null)
                    return Results.Unauthorized();

                var result = await mediator.Send(new HeartbeatDonationHoldCommand(
                    caseId, holdId, identity.Value.DonorId, identity.Value.DeviceHash), ct);

                return Respond(result);
            })
            .AllowAnonymous()
            .RequireRateLimiting("donation-hold")
            .DisableAntiforgery()
            .WithName("HeartbeatDonationHold");

        group.MapDelete("/donation-holds/{holdId:guid}", async (
                Guid caseId, Guid holdId, HttpContext http, ClaimsPrincipal user,
                ISender mediator, CancellationToken ct) =>
            {
                var identity = Identity(http, user);
                if (identity is null)
                    return Results.Unauthorized();

                var result = await mediator.Send(new CancelDonationHoldCommand(
                    caseId, holdId, identity.Value.DonorId, identity.Value.DeviceHash), ct);

                return Respond(result);
            })
            .AllowAnonymous()
            .RequireRateLimiting("donation-hold")
            .DisableAntiforgery()
            .WithName("CancelDonationHold");

        group.MapGet("/donation-presence", async (
                Guid caseId, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
            {
                var result = await mediator.Send(
                    new GetDonationPresenceQuery(caseId, IsHakim(user)), ct);
                return Respond(result);
            })
            .AllowAnonymous()
            .RequireRateLimiting("public-read")
            .WithName("GetDonationPresence");
    }

    // صاحب الحجز: المسجل من التوكن، والضيف ببصمة جهازه وعنوانه.
    // توكن موجود بس معرّفه مش صالح = 401 بدل ما يتعامل كضيف.
    private static (Guid? DonorId, string? Fingerprint, string? DeviceHash)? Identity(
        HttpContext http, ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated == true)
        {
            return Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var donorId)
                   && donorId != Guid.Empty
                ? (donorId, null, null)
                : null;
        }

        var deviceId = http.Request.Headers["X-Device-Id"].FirstOrDefault();
        return (null,
            GuestFingerprint.Compute(http.Connection.RemoteIpAddress?.ToString(), deviceId),
            GuestFingerprint.ComputeDevice(deviceId));
    }

    private static bool IsHakim(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true && user.IsInRole(CaseAccess.HakimRole);

    private static IResult Respond(DonationHoldOutcome result)
    {
        if (result.IsSuccess)
            return result.Hold is not null
                ? Results.Ok(result.Hold)
                : Results.Ok(result.Presence);

        var status = result.Code switch
        {
            DonationHoldCommandHandler.CaseNotFound => StatusCodes.Status404NotFound,
            DonationHoldCommandHandler.HoldNotFound => StatusCodes.Status404NotFound,
            DonationHoldCommandHandler.HoldForbidden => StatusCodes.Status403Forbidden,
            DonationHoldCommandHandler.CaseNotOpen => StatusCodes.Status409Conflict,
            DonationHoldCommandHandler.AmountExceedsAvailable => StatusCodes.Status409Conflict,
            DonationHoldCommandHandler.HoldExpired => StatusCodes.Status409Conflict,
            DonationHoldCommandHandler.HoldNotActive => StatusCodes.Status409Conflict,
            DonationHoldCommandHandler.HoldAlreadyConverted => StatusCodes.Status409Conflict,
            DonationHoldCommandHandler.IdempotencyKeyReused => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Json(
            new { code = result.Code, message = result.Message, presence = result.Presence },
            statusCode: status);
    }
}
