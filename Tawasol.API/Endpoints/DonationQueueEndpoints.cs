using System.Security.Claims;
using MediatR;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Donations.Queue;

namespace Tawasol.API.Endpoints;

public static class DonationQueueEndpoints
{
    // عقد طابور دفع الحالة مع الموبايل:
    // POST   /api/cases/{caseId}/donation-queue
    // POST   /api/cases/{caseId}/donation-queue/{entryId}/heartbeat
    // DELETE /api/cases/{caseId}/donation-queue/{entryId}
    // GET    /api/cases/{caseId}/donation-queue
    // المسجل بتوكنه، والضيف بـX-Device-Id (إجباري للدخول).
    public static void MapDonationQueueEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{caseId:guid}");

        group.MapPost("/donation-queue", async (
                Guid caseId, HttpRequest request, HttpContext http,
                ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
            {
                var identity = Identity(http, user);
                if (identity is null)
                    return Results.Unauthorized();
                if (identity.Value.DonorId is null && string.IsNullOrWhiteSpace(identity.Value.DeviceHash))
                    return Results.Json(
                        new { code = DonationQueueCommandHandler.DeviceRequired,
                              message = "لازم الهيدر X-Device-Id عشان تدخل طابور الدفع كضيف." },
                        statusCode: StatusCodes.Status400BadRequest);

                var result = await mediator.Send(new JoinDonationQueueCommand(
                    caseId, identity.Value.DonorId, identity.Value.Fingerprint,
                    identity.Value.DeviceHash, IsHakim(user),
                    request.Headers["Idempotency-Key"].FirstOrDefault()), ct);
                return Respond(result);
            })
            .AllowAnonymous().RequireRateLimiting("donation-queue").DisableAntiforgery()
            .WithName("JoinDonationQueue");

        group.MapPost("/donation-queue/{entryId:guid}/heartbeat", async (
                Guid caseId, Guid entryId, HttpContext http, ClaimsPrincipal user,
                ISender mediator, CancellationToken ct) =>
            {
                var identity = Identity(http, user);
                if (identity is null)
                    return Results.Unauthorized();
                var result = await mediator.Send(new HeartbeatDonationQueueCommand(
                    caseId, entryId, identity.Value.DonorId, identity.Value.DeviceHash), ct);
                return Respond(result);
            })
            .AllowAnonymous().RequireRateLimiting("donation-queue").DisableAntiforgery()
            .WithName("HeartbeatDonationQueue");

        group.MapDelete("/donation-queue/{entryId:guid}", async (
                Guid caseId, Guid entryId, HttpContext http, ClaimsPrincipal user,
                ISender mediator, CancellationToken ct) =>
            {
                var identity = Identity(http, user);
                if (identity is null)
                    return Results.Unauthorized();
                var result = await mediator.Send(new LeaveDonationQueueCommand(
                    caseId, entryId, identity.Value.DonorId, identity.Value.DeviceHash), ct);
                return Respond(result);
            })
            .AllowAnonymous().RequireRateLimiting("donation-queue").DisableAntiforgery()
            .WithName("LeaveDonationQueue");

        group.MapGet("/donation-queue", async (
                Guid caseId, HttpContext http, ClaimsPrincipal user,
                ISender mediator, CancellationToken ct) =>
            {
                var identity = Identity(http, user);
                var result = await mediator.Send(new GetDonationQueueStatusQuery(
                    caseId, identity?.DonorId, identity?.DeviceHash, IsHakim(user)), ct);
                return Respond(result);
            })
            .AllowAnonymous().RequireRateLimiting("public-read")
            .WithName("GetDonationQueueStatus");
    }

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

    private static IResult Respond(DonationQueueOutcome result)
    {
        if (result.IsSuccess)
            return Results.Ok(result.Status);
        var status = result.Code switch
        {
            DonationQueueCommandHandler.CaseNotFound => StatusCodes.Status404NotFound,
            DonationQueueCommandHandler.QueueEntryNotFound => StatusCodes.Status404NotFound,
            DonationQueueCommandHandler.QueueEntryForbidden => StatusCodes.Status403Forbidden,
            DonationQueueCommandHandler.CaseNotOpen => StatusCodes.Status409Conflict,
            DonationQueueCommandHandler.CaseCompleted => StatusCodes.Status409Conflict,
            DonationQueueCommandHandler.IdempotencyKeyReused => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
        return Results.Json(
            new { code = result.Code, message = result.Message, status = result.Status },
            statusCode: status);
    }
}
