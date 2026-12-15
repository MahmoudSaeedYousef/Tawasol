using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Features.Users.Commands.CancelAccountDeletion;
using Tawasol.Application.Features.Users.Commands.RequestAccountDeletion;
using Tawasol.Application.Features.Users.Queries.GetAccountDeletion;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.API.Endpoints;

// جسم طلب حذف الحساب: كلمة السر بس، للتوثيق قبل الإيقاف الفوري.
public record AccountDeletionRequest(string Password);

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/account");

        // طلب حذف الحساب: موثّق بكلمة السر، الحساب يتوقف فوراً،
        // والحذف النهائي بعد 30 يوم. الرد data فيها
        // { status: "scheduled", requestedAt, scheduledDeletionAt }.
        group.MapPost("/deletion-request", [Authorize] async (
            [FromBody] AccountDeletionRequest body, ClaimsPrincipal user,
            ISender mediator, CancellationToken ct) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(
                new RequestAccountDeletionCommand(userId, body.Password), ct);

            if (result.IsSuccess) return Results.Ok(result);

            return result.Errors?.FirstOrDefault() switch
            {
                AccountDeletionErrors.InvalidPassword
                    => Results.Json(result, statusCode: StatusCodes.Status401Unauthorized),
                AccountDeletionErrors.AccountLocked
                    => Results.Json(result, statusCode: StatusCodes.Status423Locked),
                AccountDeletionErrors.AccountSuspended
                    => Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
                AccountDeletionErrors.LastHakim
                    => Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                AccountDeletionErrors.UserNotFound or AccountDeletionErrors.AlreadyDeleted
                    => Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
            };
        })
        .WithName("RequestAccountDeletion")
        .RequireRateLimiting("account-deletion");

        // حالة طلب الحذف القائم، أو 404 لو مفيش طلب.
        group.MapGet("/deletion-request", [Authorize] async (
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetAccountDeletionQuery(userId), ct);

            return result.IsSuccess
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodes.Status404NotFound);
        })
        .WithName("GetAccountDeletion");

        // إلغاء طلب الحذف قبل التنفيذ، بعد دخول موثّق أثناء فترة
        // السماح. الحساب يرجع شغال فوراً.
        group.MapDelete("/deletion-request", [Authorize] async (
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new CancelAccountDeletionCommand(userId), ct);

            if (result.IsSuccess) return Results.Ok(result);

            return result.Errors?.FirstOrDefault() switch
            {
                AccountDeletionErrors.AlreadyDue
                    => Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                _ => Results.Json(result, statusCode: StatusCodes.Status404NotFound)
            };
        })
        .WithName("CancelAccountDeletion");
    }
}
