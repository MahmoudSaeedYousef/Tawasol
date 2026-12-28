using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Features.Admin.Commands.AddTestExemption;
using Tawasol.Application.Features.Admin.Commands.ChangeUserRole;
using Tawasol.Application.Features.Admin.Commands.RemoveTestExemption;
using Tawasol.Application.Features.Admin.Commands.SetRateLimitSettings;
using Tawasol.Application.Features.Admin.Commands.SaveTransferMethod;
using Tawasol.Application.Features.Admin.Commands.SetTransferMethodEnabled;
using Tawasol.Application.Features.Admin.Commands.SetDeliveryLocationVerification;
using Tawasol.Application.Features.Admin.Commands.SetUserActive;
using Tawasol.Application.Features.Admin.Commands.UpdateUser;
using Tawasol.Application.Features.Admin.RegistrationRequests;
using Tawasol.Application.Features.Admin.Queries.GetDeliveryLocationVerification;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Admin.Queries.GetAllTransferMethods;
using Tawasol.Application.Features.Admin.Queries.GetTransferMethodChangeLogs;
using Tawasol.Application.Features.Admin.Queries.GetErrorLogs;
using Tawasol.Application.Features.Admin.Queries.GetRateLimitSettings;
using Tawasol.Application.Features.Admin.Queries.GetTestExemptions;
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
// PaymentLink رابط الدفع الاختياري (لإنستاباي https://ipn.eg/... بيتحقق منه في الـhandler)
public record SaveTransferMethodRequest(string Kind, string Number, string? RecipientName, int DisplayOrder,
    string? NoteInstruction = null, string? PaymentLink = null);
public record SetTransferMethodEnabledRequest(bool IsEnabled);
// استثناء تجربة: type = "device" ومعاه fingerprint (نفس قيمة
// X-Device-Id، وبتتخزن مهشّمة) أو "account" ومعاه
// accountIdentifier (رقم موبايل أو معرّف حساب موجود)
public record AddTestExemptionRequest(
    string Type, string? Fingerprint, string? AccountIdentifier, string? Label);
// مفتاح قواعد حد المحاولات المؤقت: enabled=false بيوقفها عن الكل
// مؤقتاً وقت التجربة، وtrue بيرجّعها (الافتراضي true)
public record RateLimitSettingsRequest(bool Enabled);
// قرار الحكيم في طلب تسجيل أو استرداد كلمة سر: سبب الرفض إلزامي
// في التسجيل، واختياري في الاسترداد
public record ReviewRequestBody(bool Approve, string? Reason = null);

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
        // طلبات التسجيل المستنية موافقة الحكيم (قرار 2): الافتراضي
        // المستنية، و?status=Rejected للمرفوضة عشان إعادة الاعتماد
        app.MapGet("/api/admin/registration-requests", [Authorize(Roles = "Hakim")]
                async (string? status, ISender mediator) =>
                {
                    var result = await mediator.Send(new GetRegistrationRequestsQuery(status));
                    return Results.Ok(result);
                })
            .WithName("GetRegistrationRequests");

        app.MapPost("/api/admin/registration-requests/{userId:guid}/review",
            [Authorize(Roles = "Hakim")] async (
                Guid userId, [FromBody] ReviewRequestBody body,
                ClaimsPrincipal user, ISender mediator) =>
            {
                var reviewerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                var result = await mediator.Send(
                    new ReviewRegistrationCommand(userId, body.Approve, body.Reason, reviewerId));
                return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
            })
            .WithName("ReviewRegistration");

        // طلبات استرداد كلمة السر المستنية الحكيم (قرار 12):
        // الموافقة بترجع رابط 30 دقيقة مرة واحدة يبعته واتساب
        app.MapGet("/api/admin/password-reset-requests", [Authorize(Roles = "Hakim")]
                async (ISender mediator) =>
                {
                    var result = await mediator.Send(new GetPasswordResetRequestsQuery());
                    return Results.Ok(result);
                })
            .WithName("GetPasswordResetRequests");

        app.MapPost("/api/admin/password-reset-requests/{id:guid}/review",
            [Authorize(Roles = "Hakim")] async (
                Guid id, [FromBody] ReviewRequestBody body,
                ClaimsPrincipal user, ISender mediator) =>
            {
                var reviewerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                var result = await mediator.Send(
                    new ReviewPasswordResetCommand(id, body.Approve, body.Reason, reviewerId));
                return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
            })
            .WithName("ReviewPasswordReset");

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
                null, body.Kind, body.Number, body.RecipientName, body.DisplayOrder, actorId, body.NoteInstruction,
                body.PaymentLink));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("CreateTransferMethod");

        app.MapPut("/api/admin/settings/transfer-methods/{id:guid}", [Authorize(Roles = "Hakim")] async (
            Guid id, [FromBody] SaveTransferMethodRequest body, ClaimsPrincipal user, ISender mediator) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new SaveTransferMethodCommand(
                id, body.Kind, body.Number, body.RecipientName, body.DisplayOrder, actorId, body.NoteInstruction,
                body.PaymentLink));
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


        // استثناءات التجربة المعتمدة (أجهزة وحسابات صاحب المنصة):
        // بتعدّي حدود محاولات التبرع عشان التجربة ما تتوقفش،
        // وحدود باقي الناس زي ما هي. الحكيم بس يدير القائمة،
        // وبصمة الجهاز بتتخزن مهشّمة والمعاينة مقنّعة.
        app.MapGet("/api/admin/test-exemptions", [Authorize(Roles = "Hakim")]
                async (ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
                {
                    var result = await mediator.Send(
                        new GetTestExemptionsQuery(user.IsInRole("Hakim")), ct);
                    return result.IsSuccess
                        ? Results.Ok(result.Data)
                        : Results.Json(result, statusCode: StatusCodes.Status403Forbidden);
                })
            .WithName("GetTestExemptions");

        app.MapPost("/api/admin/test-exemptions", [Authorize(Roles = "Hakim")]
                async ([FromBody] AddTestExemptionRequest body, ClaimsPrincipal user,
                    ISender mediator, CancellationToken ct) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new AddTestExemptionCommand(
                        body.Type, body.Fingerprint, body.AccountIdentifier, body.Label,
                        actorId, user.IsInRole("Hakim")), ct);
                    if (result.IsSuccess) return Results.Ok(result.Data);
                    return Results.Json(result, statusCode:
                        result.Errors?.FirstOrDefault() == AddTestExemptionCommandHandler.Forbidden
                            ? StatusCodes.Status403Forbidden
                            : StatusCodes.Status400BadRequest);
                })
            .WithName("AddTestExemption");

        app.MapDelete("/api/admin/test-exemptions/{id:guid}", [Authorize(Roles = "Hakim")]
                async (Guid id, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new RemoveTestExemptionCommand(
                        id, actorId, user.IsInRole("Hakim")), ct);
                    if (result.IsSuccess) return Results.NoContent();
                    return Results.Json(result, statusCode:
                        result.Errors?.FirstOrDefault() == RemoveTestExemptionCommandHandler.NotFound
                            ? StatusCodes.Status404NotFound
                            : StatusCodes.Status403Forbidden);
                })
            .WithName("RemoveTestExemption");

        // مفتاح مؤقت لقواعد حد المحاولات كلها عند الحكيم: إيقافه
        // بيوقف حدود المعدل وسقف تبرع الضيف اليومي عن الكل وقت
        // التجربة، وتشغيله بيرجّعها واستثناءات التجربة شغالة في
        // الحالتين. قواعد أمان الفلوس مش داخلة تحت المفتاح.
        app.MapGet("/api/admin/rate-limit-settings", [Authorize(Roles = "Hakim")]
                async (ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
                {
                    var result = await mediator.Send(
                        new GetRateLimitSettingsQuery(user.IsInRole("Hakim")), ct);
                    return result.IsSuccess
                        ? Results.Ok(result.Data)
                        : Results.Json(result, statusCode: StatusCodes.Status403Forbidden);
                })
            .WithName("GetRateLimitSettings");

        app.MapPut("/api/admin/rate-limit-settings", [Authorize(Roles = "Hakim")]
                async ([FromBody] RateLimitSettingsRequest body, ClaimsPrincipal user,
                    ISender mediator, CancellationToken ct) =>
                {
                    var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                    var result = await mediator.Send(new SetRateLimitSettingsCommand(
                        body.Enabled, actorId, user.IsInRole("Hakim")), ct);
                    return result.IsSuccess
                        ? Results.Ok(result.Data)
                        : Results.Json(result, statusCode: StatusCodes.Status403Forbidden);
                })
            .WithName("SetRateLimitSettings");

        // group.MapGet("/village-stats", async (ISender mediator) =>
        // {
        //     var result = await mediator.Send(new GetVillageStatsQuery());
        //     return Results.Ok(result);
        // })
        // .WithName("GetVillageStats");
    }
}
