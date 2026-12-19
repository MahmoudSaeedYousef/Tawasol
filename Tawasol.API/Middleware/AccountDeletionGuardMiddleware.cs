using System.Security.Claims;
using System.Text.Json;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.API.Middleware;

// إيقاف فوري لحساب موقوف من الحكيم أو طالب حذف: توكن الدخول الحالي (15 دقيقة) والجلسة
// المقيدة اللي بتتفتح بكلمة السر أثناء فترة السماح ما يعدّوش غير
// لمسار طلب الحذف نفسه (عرض/إلغاء) وتسجيل الخروج. أي استخدام عادي
// تاني بيرجع 403، والحساب المحذوف نهائياً بيرجع 401. الزائر من غير
// توكن ما بيتأثرش، التصفح العام والتبرع كضيف زي ما هم.
public class AccountDeletionGuardMiddleware(RequestDelegate next)
{
    private static readonly PathString DeletionRequestPath = "/api/account/deletion-request";
    private static readonly PathString LogoutPath = "/api/auth/logout";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || !Guid.TryParse(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await next(context);
            return;
        }

        var service = context.RequestServices
            .GetRequiredService<IAccountDeletionService>();
        var state = await service.GetAccessStateAsync(userId, context.RequestAborted);

        if (state == AccountAccessState.Normal)
        {
            await next(context);
            return;
        }

        if (state == AccountAccessState.DeletionPending
            && IsAllowedWhilePending(context.Request))
        {
            await next(context);
            return;
        }

        // الموقوف من الحكيم يقدر يسجل خروج بس، وأي طلب مصادق تاني
        // بيقف فورًا حتى لو التوكن لسه ساري (قرار 18)
        if (state == AccountAccessState.Suspended
            && context.Request.Path.Equals(LogoutPath, StringComparison.OrdinalIgnoreCase)
            && HttpMethods.IsPost(context.Request.Method))
        {
            await next(context);
            return;
        }

        var (statusCode, code, message) = state switch
        {
            AccountAccessState.Deleted =>
                (StatusCodes.Status401Unauthorized, "ACCOUNT_DELETED",
                    "الحساب محذوف نهائياً."),
            AccountAccessState.Suspended =>
                (StatusCodes.Status403Forbidden, "ACCOUNT_SUSPENDED",
                    "الحساب موقوف حاليًا. تواصل مع إدارة واصل لو محتاج مساعدة."),
            _ =>
                (StatusCodes.Status403Forbidden, "ACCOUNT_DELETION_PENDING",
                    "الحساب موقوف بطلب حذف قائم. تقدر تلغي الطلب قبل ميعاد التنفيذ، أو تستنى الحذف النهائي.")
        };

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        var result = Result.Failure(code, message);
        var json = JsonSerializer.Serialize(result,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        await context.Response.WriteAsync(json, context.RequestAborted);
    }

    private static bool IsAllowedWhilePending(HttpRequest request) =>
        request.Path.Equals(DeletionRequestPath, StringComparison.OrdinalIgnoreCase)
        || (request.Path.Equals(LogoutPath, StringComparison.OrdinalIgnoreCase)
            && HttpMethods.IsPost(request.Method));
}
