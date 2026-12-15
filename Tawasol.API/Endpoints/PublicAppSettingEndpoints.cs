using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Features.Admin.Commands.UpdateAppSetting;
using Tawasol.Application.Features.Admin.Queries.GetAppSettings;
using Tawasol.Application.Features.Settings.Queries.GetPublicSettings;

namespace Tawasol.API.Endpoints;

public record UpdatePublicAppSettingRequest(string Value, string? DisplayValue = null);

public static class PublicAppSettingEndpoints
{
    public static void MapPublicAppSettingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/settings/public", async (ISender mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetPublicSettingsQuery(), ct)))
            .AllowAnonymous()
            .RequireRateLimiting("public-read")
            .WithName("GetPublicSettings");

        var admin = app.MapGroup("/api/admin/settings/app")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Hakim" });

        admin.MapGet("", async (string? group, ISender mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetAppSettingsQuery(group), ct)))
            .WithName("GetAppSettings");

        admin.MapPut("/{key}", async (
            string key, [FromBody] UpdatePublicAppSettingRequest body,
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
                return Results.Forbid();

            var result = await mediator.Send(
                new UpdateAppSettingCommand(key, body.Value, body.DisplayValue, actorId), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("UpdateAppSetting");
    }
}
