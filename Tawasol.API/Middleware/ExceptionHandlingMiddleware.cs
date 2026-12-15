using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Tawasol.Domain.Exceptions;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Exceptions;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.API.Middleware;

public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, ICaseUpdateService caseUpdateService)
    {
        var startedAt = Stopwatch.GetTimestamp();

        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);

            // العلامة دي بتمنع BusinessErrorLoggingMiddleware من تسجيل نفس الطلب مرتين
            context.Items[ErrorLogFields.AlreadyLoggedKey] = true;

            logger.LogError(ex, ErrorLogFields.Template,
                ErrorLogFields.Build(context, ErrorLogFields.ExceptionCategory, startedAt));

            // شاشة سجل الأخطاء عند الحكيم تتحدث لحظياً؛ البث مايوقعش الرد
            try
            {
                await caseUpdateService.NotifyErrorLogCreatedAsync(
                    ErrorLogFields.ExceptionCategory, context.Response.StatusCode);
            }
            catch { }
        }
    }

    private static Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var code = HttpStatusCode.InternalServerError;
        Result? result = null;

        switch (exception)
        {
            case ValidationException validationException:
                code = HttpStatusCode.BadRequest;
                // Format errors as a list of "Property: Message" for simplicity or return the dictionary directly.
                // For Flutter UI, we'll flatten the dictionary to a list of error strings for the Errors property.
                var flattenedErrors = validationException.Errors
                    .SelectMany(kvp => kvp.Value.Select(msg => $"{kvp.Key}: {msg}"))
                    .ToList();
                result = Result.Failure(flattenedErrors, "فشل التحقق من البيانات");
                break;
            case NotFoundException notFoundException:
                code = HttpStatusCode.NotFound;
                result = Result.Failure(notFoundException.Message, "العنصر غير موجود");
                break;
            case DomainException domainException:
                code = HttpStatusCode.BadRequest;
                result = Result.Failure(domainException.Message, "خطأ في منطق الأعمال");
                break;
            default:
                result = Result.Failure("حدث خطأ داخلي في الخادم", "فشلت العملية");
                break;
        }

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = (int)code;

        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        return context.Response.WriteAsync(JsonSerializer.Serialize(result, options));
    }
}
