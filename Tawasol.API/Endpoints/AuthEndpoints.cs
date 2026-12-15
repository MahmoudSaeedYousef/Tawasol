using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Features.Auth.Commands.Login;
using Tawasol.Application.Features.Auth.Commands.Logout;
using Tawasol.Application.Features.Auth.Commands.RefreshToken;
using Tawasol.Application.Features.Auth.Commands.Register;

namespace Tawasol.API.Endpoints;

public record LogoutRequest(string RefreshToken, string? DeviceToken = null);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/register", async ([FromBody] RegisterCommand command, ISender mediator) =>
        {
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .WithName("Register")
        .RequireRateLimiting("auth-register");

        group.MapPost("/login", async ([FromBody] LoginCommand command, ISender mediator) =>
        {
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .WithName("Login")
        .RequireRateLimiting("auth-login");

        group.MapPost("/refresh", async ([FromBody] RefreshTokenCommand command, ISender mediator) =>
        {
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .WithName("RefreshToken")
        .RequireRateLimiting("auth-refresh");

        // تسجيل الخروج: يُبطل رمز التجديد المرسل ويمسح توكن إشعارات الجهاز
        // اللي بيخرج (لو اتبعت)، عشان الجهاز ما يستقبلش إشعارات الحساب بعد
        // الخروج. يتطلب توكن دخول صالح.
        group.MapPost("/logout", [Authorize] async ([FromBody] LogoutRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new LogoutCommand(userId, body.RefreshToken, body.DeviceToken));
            return Results.Ok(result);
        })
        .WithName("Logout");
    }
}
