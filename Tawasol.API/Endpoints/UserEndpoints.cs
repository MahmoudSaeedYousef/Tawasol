using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Users.Commands.DeleteUser;
using Tawasol.Application.Features.Users.Commands.ReviewIdentity;
using Tawasol.Application.Features.Users.Commands.SubmitIdentity;
using Tawasol.Application.Features.Users.Commands.UpdateDeviceToken;
using Tawasol.Application.Features.Users.Commands.UpdatePreferredLanguage;
using Tawasol.Application.Features.Users.Queries.GetPendingIdentities;
using Tawasol.Application.Features.Users.Queries.GetUserDeletionPreview;
using Tawasol.Application.Features.Users.Queries.GetUserProfile;

namespace Tawasol.API.Endpoints;

// جسم قرار الحكيم في صورة البطاقة: موافقة أو رفض، وسبب الرفض إلزامي
public record ReviewIdentityRequest(bool Approve, string? Reason);

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users");

        group.MapGet("/profile", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetUserProfileQuery(userId));
            return Results.Ok(result);
        })
        .WithName("GetUserProfile");

        // رفع صورة البطاقة: للمستخدم المسجل بس، multipart بحقل identityImage
        // (أو image، أو أول ملف في الطلب). نفس منظومة الإيصالات في الفحص والتخزين،
        // وصورة بس: JPG أو PNG.
        group.MapPost("/identity", [Authorize] async (HttpRequest request, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

            if (!request.HasFormContentType)
                return Results.BadRequest(Result<SubmitIdentityResponseDto>.Failure(
                    SubmitIdentityCommandHandler.InvalidRequest,
                    "الطلب لازم يكون multipart وفيه صورة البطاقة."));

            var form = await request.ReadFormAsync(ct);
            var uploaded = form.Files.GetFile("identityImage")
                ?? form.Files.GetFile("image")
                ?? form.Files.FirstOrDefault();

            if (uploaded is not { Length: > 0 })
                return Results.BadRequest(Result<SubmitIdentityResponseDto>.Failure(
                    SubmitIdentityCommandHandler.InvalidRequest, "مفيش صورة بطاقة في الطلب."));

            var result = await mediator.Send(new SubmitIdentityCommand(
                userId, new FileModel(uploaded.OpenReadStream(), uploaded.FileName, uploaded.ContentType)), ct);

            if (result.IsSuccess) return Results.Ok(result);

            return result.Errors?.FirstOrDefault() switch
            {
                SubmitIdentityCommandHandler.UnderReview or SubmitIdentityCommandHandler.AlreadyVerified
                    => Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                SubmitIdentityCommandHandler.UserNotFound
                    => Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
            };
        })
        .WithName("SubmitIdentity");

        // طابور مراجعة الهوية عند الحكيم: مين، وصورة البطاقة، وامتى قدّم
        group.MapGet("/identity/pending", [Authorize(Roles = "Hakim")] async (ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetPendingIdentitiesQuery(), ct);
            return Results.Ok(result);
        })
        .WithName("GetPendingIdentities");

        // قرار الحكيم في صورة البطاقة: موافقة أو رفض بسبب مكتوب إلزامي
        group.MapPost("/identity/{userId:guid}/review", [Authorize(Roles = "Hakim")] async (
            Guid userId, [FromBody] ReviewIdentityRequest body, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var reviewerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new ReviewIdentityCommand(userId, body.Approve, body.Reason, reviewerId), ct);

            if (result.IsSuccess) return Results.Ok(result);

            return result.Errors?.FirstOrDefault() switch
            {
                ReviewIdentityCommandHandler.UserNotFound
                    => Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                ReviewIdentityCommandHandler.NotPending
                    => Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
            };
        })
        .WithName("ReviewIdentity");

        // معاينة حذف مستخدم: أرقام اللي هيتمسح بس، عشان رسالة التأكيد في الموبايل
        group.MapGet("/{id:guid}/deletion-preview", [Authorize(Roles = "Hakim")] async (
            Guid id, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetUserDeletionPreviewQuery(id), ct);

            if (result.IsSuccess) return Results.Ok(result);

            return Results.Json(result, statusCode: StatusCodes.Status404NotFound);
        })
        .WithName("GetUserDeletionPreview");

        // حذف نهائي لمستخدم (أداة تنضيف للتطوير). مقفولة افتراضياً من الإعدادات،
        // وممنوعة على حسابات الحكام وعلى حسابك أنت.
        group.MapDelete("/{id:guid}", [Authorize(Roles = "Hakim")] async (
            Guid id, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new DeleteUserCommand(id, actorId), ct);

            if (result.IsSuccess) return Results.Ok(result);

            return result.Errors?.FirstOrDefault() switch
            {
                DeleteUserCommandHandler.UserNotFound
                    => Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                DeleteUserCommandHandler.Disabled
                    => Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
                _ => Results.Json(result, statusCode: StatusCodes.Status409Conflict)
            };
        })
        .WithName("DeleteUser");

        group.MapPatch("/device-token", [Authorize] async ([FromBody] string token, ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new UpdateDeviceTokenCommand(userId, token));
            return Results.Ok(result);
        })
        .WithName("UpdateDeviceToken");

        // لغة الواجهة على الحساب: الموبايل بيزامنها عند تغيير اللغة
        // وعند الدخول، ونصوص الإشعارات (المحفوظة وشاشة القفل) بتتكتب
        // بيها. القيمة بتتطبيع لـ ar أو en والرد هو المحفوظ فعلًا.
        group.MapPatch("/language", [Authorize] async (UpdatePreferredLanguageRequest request, ClaimsPrincipal user, ISender mediator) =>
        {
            var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new UpdatePreferredLanguageCommand(userId, request.Language));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("UpdatePreferredLanguage");
    }
}

public record UpdatePreferredLanguageRequest(string? Language);
