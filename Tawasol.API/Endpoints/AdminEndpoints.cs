using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Features.Admin.Commands.ChangeUserRole;
using Tawasol.Application.Features.Admin.Queries.GetSystemFinanceSummary;
using Tawasol.Application.Features.Admin.Queries.GetVillageStats;

namespace Tawasol.API.Endpoints;

public record ChangeRoleRequest(string Role);

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/dashboard");

        group.MapGet("/summary", [Authorize(Roles = "Hakim")] async (ISender mediator) =>
        {
            var result = await mediator.Send(new GetSystemFinanceSummaryQuery());
            return Results.Ok(result);
        })
        .WithName("GetSystemFinanceSummary");

        // تغيير دور مستخدم: للحكيم فقط، ويُسجَّل من فعلها. AspNetUserRoles هو المصدر الوحيد للدور.
        app.MapPut("/api/admin/users/{id:guid}/role", [Authorize(Roles = "Hakim")] async (
            Guid id, [FromBody] ChangeRoleRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new ChangeUserRoleCommand(id, body.Role, actorId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("ChangeUserRole");

        // group.MapGet("/village-stats", async (ISender mediator) =>
        // {
        //     var result = await mediator.Send(new GetVillageStatsQuery());
        //     return Results.Ok(result);
        // })
        // .WithName("GetVillageStats");
    }
}
