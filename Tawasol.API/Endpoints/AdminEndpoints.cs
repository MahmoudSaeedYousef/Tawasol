using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Features.Admin.Commands.ChangeUserRole;
using Tawasol.Application.Features.Admin.Commands.SaveTransferMethod;
using Tawasol.Application.Features.Admin.Commands.SetTransferMethodEnabled;
using Tawasol.Application.Features.Admin.Commands.SetDeliveryLocationVerification;
using Tawasol.Application.Features.Admin.Commands.SetUserActive;
using Tawasol.Application.Features.Admin.Commands.UpdateUser;
using Tawasol.Application.Features.Admin.Queries.GetDeliveryLocationVerification;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Admin.Queries.GetAllTransferMethods;
using Tawasol.Application.Features.Admin.Queries.GetTransferMethodChangeLogs;
using Tawasol.Application.Features.Admin.Queries.GetErrorLogs;
using Tawasol.Application.Features.Admin.Queries.GetSystemFinanceSummary;
using Tawasol.Application.Features.Admin.Queries.GetUsers;
using Tawasol.Application.Features.Admin.Queries.GetVillageStats;

namespace Tawasol.API.Endpoints;

public record ChangeRoleRequest(string Role);
public record DeliveryLocationVerificationRequest(bool Enabled);
public record UpdateUserRequest(string FullName, string PhoneNumber, string? Role);
// سبب التعطيل اختياري: بيتحفظ مع وقت التعطيل وبيظهر في قايمة المستخدمين
public record SetUserActiveRequest(bool IsActive, string? Reason = null);
// طرق التحويل: نفس الحقول اللي بتتعدّل من لوحة الحكيم
// NoteInstruction كلمة/تعليمة الملاحظة الاختيارية لخانة ملاحظة التحويل
public record SaveTransferMethodRequest(string Kind, string Number, string? RecipientName, int DisplayOrder,
    string? NoteInstruction = null);
public record SetTransferMethodEnabledRequest(bool IsEnabled);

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

        // سجل أخطاء السيرفر: مش لكل الحكام — لأرقام محددة في Admin:ErrorLogsPhones بس.
        // الأحدث الأول، بترقيم صفحات، وفلترة اختيارية بالتصنيف أو بنص في المسار.
        app.MapGet("/api/admin/logs", [Authorize(Roles = "Hakim")]
                async (int? pageNumber, int? pageSize, string? category, string? search,
                    ClaimsPrincipal user, IConfiguration configuration, ISender mediator) =>
                {
                    // ClaimTypes.Name هو رقم الموبايل، لأنه UserName وقت إنشاء التوكن
                    if (!ErrorLogsAccessPolicy.IsAllowed(
                            user.FindFirstValue(ClaimTypes.Name),
                            user.IsInRole("Hakim"),
                            configuration))
                    {
                        return Results.Forbid();
                    }

                    var result = await mediator.Send(new GetErrorLogsQuery(
                        pageNumber ?? 1,
                        pageSize ?? 25,
                        category,
                        search));
                    return Results.Ok(result);
                })
            .WithName("GetErrorLogs");

        // صفحة المستخدمين والباحثين: قائمة وبحث، تعديل بيانات، وتعطيل/تفعيل.
        // مفيش حذف نهائي: التعطيل بيقفل الدخول وبيحفظ التاريخ المربوط بالحساب.
        app.MapGet("/api/admin/users", [Authorize(Roles = "Hakim")]
                async (int? pageNumber, int? pageSize, string? search, string? role, string? status,
                    string? identityStatus, string? sort, ISender mediator) =>
                {
                    var result = await mediator.Send(new GetUsersQuery(
                        PageNumber: pageNumber ?? 1,
                        PageSize: pageSize ?? 25,
                        Search: search,
                        IdentityStatus: identityStatus,
                        Sort: sort,
                        Role: role,
                        Status: status));
                    return Results.Ok(result);
                })
            .WithName("GetUsers");

        app.MapPatch("/api/admin/users/{id:guid}", [Authorize(Roles = "Hakim")] async (
            Guid id, [FromBody] UpdateUserRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new UpdateUserCommand(
                id, body.FullName, body.PhoneNumber, body.Role, actorId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("UpdateUser");

        app.MapPatch("/api/admin/users/{id:guid}/status", [Authorize(Roles = "Hakim")] async (
            Guid id, [FromBody] SetUserActiveRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

            // التعطيل ليه كوماند بسب؛ التفعيل بيرجع الحساب شغال وبيمسح السبب
            var result = body.IsActive
                ? await mediator.Send(new SetUserActiveCommand(id, true, actorId))
                : await mediator.Send(new SuspendUserCommand(id, body.Reason, actorId));

            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("SetUserActive");

        // طرق التحويل: القايمة الكاملة (المقفول والمفتوح) عشان اللوحة تقدر تشغّل
        // وتوقف وتعدّل الرقم والاسم والترتيب من غير ديبلوي.
        app.MapGet("/api/admin/settings/transfer-methods", [Authorize(Roles = "Hakim")] async (ISender mediator) =>
        {
            var result = await mediator.Send(new GetAllTransferMethodsQuery());
            return Results.Ok(result);
        })
        .WithName("GetAllTransferMethods");

        app.MapPost("/api/admin/settings/transfer-methods", [Authorize(Roles = "Hakim")] async (
            [FromBody] SaveTransferMethodRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new SaveTransferMethodCommand(
                null, body.Kind, body.Number, body.RecipientName, body.DisplayOrder, actorId, body.NoteInstruction));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("CreateTransferMethod");

        app.MapPut("/api/admin/settings/transfer-methods/{id:guid}", [Authorize(Roles = "Hakim")] async (
            Guid id, [FromBody] SaveTransferMethodRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new SaveTransferMethodCommand(
                id, body.Kind, body.Number, body.RecipientName, body.DisplayOrder, actorId, body.NoteInstruction));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("UpdateTransferMethod");

        app.MapPatch("/api/admin/settings/transfer-methods/{id:guid}/enabled", [Authorize(Roles = "Hakim")] async (
            Guid id, [FromBody] SetTransferMethodEnabledRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new SetTransferMethodEnabledCommand(id, body.IsEnabled, actorId));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("SetTransferMethodEnabled");

        // سجل تغييرات طرق التحويل: مين غيّر إيه وامتى، قبل وبعد. للحكيم بس.
        app.MapGet("/api/admin/settings/transfer-methods/change-logs", [Authorize(Roles = "Hakim")] async (
            int? take, ISender mediator) =>
        {
            var result = await mediator.Send(new GetTransferMethodChangeLogsQuery(take ?? 100));
            return Results.Ok(result);
        })
        .WithName("GetTransferMethodChangeLogs");

        // group.MapGet("/village-stats", async (ISender mediator) =>
        // {
        //     var result = await mediator.Send(new GetVillageStatsQuery());
        //     return Results.Ok(result);
        // })
        // .WithName("GetVillageStats");
    }
}
