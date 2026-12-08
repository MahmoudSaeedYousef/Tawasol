using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Features.Admin.Commands.ChangeUserRole;
using Tawasol.Application.Features.Admin.Commands.SetDeliveryLocationVerification;
using Tawasol.Application.Features.Admin.Queries.GetDeliveryLocationVerification;
using Tawasol.Application.Features.Admin.Queries.GetErrorLogs;
using Tawasol.Application.Features.Admin.Queries.GetSystemFinanceSummary;
using Tawasol.Application.Features.Admin.Queries.GetVillageStats;

namespace Tawasol.API.Endpoints;

public record ChangeRoleRequest(string Role);
public record DeliveryLocationVerificationRequest(bool Enabled);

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

        // قفل/فتح فحص موقع التسليم من صفحة إعدادات المدير: للحكيم فقط، والتغيير بيتسجل بمين عمله.
        app.MapGet("/api/admin/settings/delivery-location-verification", [Authorize(Roles = "Hakim")] async (ISender mediator) =>
        {
            var result = await mediator.Send(new GetDeliveryLocationVerificationQuery());
            return Results.Ok(result);
        })
        .WithName("GetDeliveryLocationVerification");

        app.MapPut("/api/admin/settings/delivery-location-verification", [Authorize(Roles = "Hakim")] async (
            [FromBody] DeliveryLocationVerificationRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new SetDeliveryLocationVerificationCommand(body.Enabled, actorId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("SetDeliveryLocationVerification");

        // سجل أخطاء السيرفر: للحكيم فقط، الأحدث الأول، بترقيم صفحات، وفلترة
        // اختيارية بالتصنيف أو بنص في المسار.
        app.MapGet("/api/admin/logs", [Authorize(Roles = "Hakim")]
                async (int? pageNumber, int? pageSize, string? category, string? search, ISender mediator) =>
                {
                    var result = await mediator.Send(new GetErrorLogsQuery(
                        pageNumber ?? 1,
                        pageSize ?? 25,
                        category,
                        search));
                    return Results.Ok(result);
                })
            .WithName("GetErrorLogs");

        // group.MapGet("/village-stats", async (ISender mediator) =>
        // {
        //     var result = await mediator.Send(new GetVillageStatsQuery());
        //     return Results.Ok(result);
        // })
        // .WithName("GetVillageStats");
    }
}
