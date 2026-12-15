using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Tawasol.Application.Features.Notifications.Commands.MarkAllNotificationsAsRead;
using Tawasol.Application.Features.Notifications.Commands.SyncHomeBannerState;
using Tawasol.Application.Features.Notifications.HomeBanner;
using Tawasol.Application.Features.Notifications.Queries.GetHomeBannerState;
using Tawasol.Application.Features.Notifications.Commands.MarkNotificationAsRead;
using Tawasol.Application.DTOs.Notifications;
using Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreference;
using Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreferences;
using Tawasol.Application.Features.Notifications.Queries.GetMyNotifications;
using Tawasol.Application.Features.Notifications.Queries.GetNotificationPreference;
using Tawasol.Application.Features.Notifications.Queries.GetNotificationPreferences;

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

        // التفضيلات المفصلة: تصنيفات وهدوء وفوري/ملخص على الحساب.
        // endpoint منفصل عشان /preference القديم (bool) يفضل شغال
        // للنسخ القديمة من التطبيق.
        group.MapGet("/preferences", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetNotificationPreferencesQuery(userId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("GetNotificationPreferences");

        group.MapPatch("/preferences", [Authorize] async (NotificationPreferencesDto request, ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new UpdateNotificationPreferencesCommand(userId, request));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("UpdateNotificationPreferences");

        // حالة بانر الرئيسية على الحساب: «اتشاف» والإغلاق والتأجيل
        // بيتزامنوا بين أجهزة نفس الحساب من هنا. الحساب من التوكن
        // بس، فحساب تاني على نفس الجهاز ما يرثش حالة اللي قبله.
        group.MapGet("/home-banner-state", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetHomeBannerStateQuery(userId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("GetHomeBannerState");

        group.MapPut("/home-banner-state", [Authorize] async (SyncHomeBannerStateRequest request, ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new SyncHomeBannerStateCommand(
                userId, request.Entries ?? new List<HomeBannerStateEntryDto>(), request.Migration));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("SyncHomeBannerState");
    }
}

public record UpdateNotificationPreferenceRequest(bool Enabled);
