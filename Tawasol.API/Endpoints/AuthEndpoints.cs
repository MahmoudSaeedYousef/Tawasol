using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Features.Auth.Commands.ChangePassword;
using Tawasol.Application.Features.Auth.Commands.Login;
using Tawasol.Application.Features.Auth.Commands.Logout;
using Tawasol.Application.Features.Auth.Commands.RefreshToken;
using Tawasol.Application.Features.Auth.Commands.Register;
using Tawasol.Application.Features.Auth.PasswordReset;

namespace Tawasol.API.Endpoints;

// جسم الخروج: الرمز نفسه بيعرّف الجلسة، فمش لازم access صالح.
public record LogoutRequest(string RefreshToken, string? DeviceToken = null, string? DeviceId = null);

// جسم تغيير كلمة السر: كلمة السر الحالية والجديدة + رمز تجديد الجهاز
// الحالي عشان عائلته تتدوّر وترجع بزوج جديد.
public record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    string RefreshToken,
    string? DeviceId = null);

public record PasswordResetRequestBody(string PhoneNumber);
public record PasswordResetValidateBody(string Token);
public record PasswordResetConfirmBody(string Token, string NewPassword);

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

        // تجديد الجلسة: النجاح 200 بزوج جديد، والفشل بجسم Result فيه
        // code ثابت (SESSION_EXPIRED/SESSION_INVALID/SESSION_REVOKED/
        // SESSION_REUSE_DETECTED/ACCOUNT_SUSPENDED/ACCOUNT_DELETION_PENDING)
        // عشان العميل يفرّق بين «انتهت» و«اتلغت» من غير تخمين، وكلها
        // 401. الاستثناء ACCOUNT_LOCKED: قفل مؤقت عابر بيرد 429 مع
        // Retry-After (هيدر وجسم) والجلسة بتفضل حية، فالعميل ما
        // يمسحش جلسته ولا يخرج صاحبه بسبب محاولات دخول فاشلة.
        group.MapPost("/refresh", async (
            [FromBody] RefreshTokenCommand command, ISender mediator, HttpContext http) =>
        {
            var result = await mediator.Send(command);

            if (result.IsSuccess) return Results.Ok(result);

            if (result.Code == SessionErrorCodes.AccountLocked)
            {
                if (result.RetryAfterSeconds is { } retryAfterSeconds)
                    http.Response.Headers.RetryAfter =
                        Math.Max(1, retryAfterSeconds).ToString();

                return Results.Json(
                    result, statusCode: StatusCodes.Status429TooManyRequests);
            }

            return Results.Json(result, statusCode: StatusCodes.Status401Unauthorized);
        })
        .WithName("RefreshToken")
        .RequireRateLimiting("auth-refresh");

        // تسجيل الخروج: يُبطل عائلة الجلسة بتاعة الرمز المرسل (الجهاز ده
        // بس) ويمسح توكن إشعاراته. مش بيتطلب access صالح، وبيرد 200
        // دايماً حتى لو الرمز ميت أو مجهول: مفيش تسريب، والخروج ما بيتعلقش.
        group.MapPost("/logout", async ([FromBody] LogoutRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            Guid? userId = null;
            if (user.Identity?.IsAuthenticated == true
                && Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed))
            {
                userId = parsed;
            }

            var result = await mediator.Send(
                new LogoutCommand(userId, body.RefreshToken, body.DeviceToken, body.DeviceId));

            return Results.Ok(result);
        })
        .WithName("Logout")
        .RequireRateLimiting("auth-logout");

        // تغيير كلمة السر (باك إند فقط في هذه المرة): يتطلب access صالحاً،
        // بيقفل كل عائلات المستخدم التانية بسبب PasswordChanged، ويدوّر
        // عائلة الجهاز الحالي فيرد بزوج جديد.
        group.MapPost("/change-password", [Authorize] async (
            [FromBody] ChangePasswordRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var result = await mediator.Send(new ChangePasswordCommand(
                userId, body.CurrentPassword, body.NewPassword, body.RefreshToken, body.DeviceId));

            if (result.IsSuccess) return Results.Ok(result);

            // جلسة مش سارية = 401، وكلمة سر حالية غلط أو كلمة جديدة مرفوضة = 400
            return result.Code == SessionErrorCodes.SessionInvalid
                ? Results.Json(result, statusCode: StatusCodes.Status401Unauthorized)
                : Results.Json(result, statusCode: StatusCodes.Status400BadRequest);
        })
        .WithName("ChangePassword")
        .RequireRateLimiting("auth-password");

        // استرداد كلمة السر بطلب للحكيم (قرار 12): طلب من شاشة
        // الدخول، والرد عام دايمًا عشان ما يكشفش الرقم مسجل أو لأ.
        group.MapPost("/password-reset/request", async (
            [FromBody] PasswordResetRequestBody body, ISender mediator) =>
        {
            var result = await mediator.Send(new RequestPasswordResetCommand(body.PhoneNumber));
            return Results.Ok(result);
        })
        .WithName("RequestPasswordReset")
        .RequireRateLimiting("auth-password-reset");

        // فحص رابط الاسترداد: الصفحة تعرف إنه انتهى قبل ما
        // المستخدم يكتب كلمة السر، وتقوله يعمل طلب جديد.
        group.MapPost("/password-reset/validate", async (
            [FromBody] PasswordResetValidateBody body, ISender mediator) =>
        {
            var result = await mediator.Send(new ValidatePasswordResetTokenCommand(body.Token));
            return Results.Ok(result);
        })
        .WithName("ValidatePasswordResetToken")
        .RequireRateLimiting("auth-password-reset");

        group.MapPost("/password-reset/confirm", async (
            [FromBody] PasswordResetConfirmBody body, ISender mediator) =>
        {
            var result = await mediator.Send(
                new ConfirmPasswordResetCommand(body.Token, body.NewPassword));
            return result.IsSuccess
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodes.Status400BadRequest);
        })
        .WithName("ConfirmPasswordReset")
        .RequireRateLimiting("auth-password-reset");
    }
}
