using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Tawasol.Application.Features.Notifications.Commands.MarkAllNotificationsAsRead;
using Tawasol.Application.Features.Notifications.Commands.MarkNotificationAsRead;
using Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreference;
using Tawasol.Application.Features.Notifications.Queries.GetMyNotifications;
using Tawasol.Application.Features.Notifications.Queries.GetNotificationPreference;

namespace Tawasol.API.Endpoints;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications");

        group.MapGet("/", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetMyNotificationsQuery(userId));
            return Results.Ok(result);
        })
        .WithName("GetMyNotifications");

        // تعليم إشعار واحد كمقروء — الشاشة بتناديها لما المستخدم يدوس على الإشعار
        group.MapPatch("/{notificationId:guid}/read", [Authorize] async (Guid notificationId, ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new MarkNotificationAsReadCommand(userId, notificationId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("MarkNotificationAsRead");

        // تعليم الكل كمقروء — زرار "علّم الكل مقروء"
        group.MapPatch("/read-all", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new MarkAllNotificationsAsReadCommand(userId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("MarkAllNotificationsAsRead");

        // تفضيل الإشعارات على الحساب: السويتش في حسابي والإعدادات بيقراه
        // ويكتبه هنا، وFcmService بيحترمه قبل أي push.
        group.MapGet("/preference", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetNotificationPreferenceQuery(userId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("GetNotificationPreference");

        group.MapPatch("/preference", [Authorize] async (UpdateNotificationPreferenceRequest request, ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new UpdateNotificationPreferenceCommand(userId, request.Enabled));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("UpdateNotificationPreference");
    }
}

public record UpdateNotificationPreferenceRequest(bool Enabled);
