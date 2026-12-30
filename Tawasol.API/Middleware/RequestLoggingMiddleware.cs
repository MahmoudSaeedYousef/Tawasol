using System.Diagnostics;

namespace Tawasol.API.Middleware;

/// <summary>
/// سطر واحد لكل طلب: الطريقة والمسار وكود الرد والمدة.
/// بيحل محل سطور ASP.NET الداخلية (CORS وendpoint وWriting value)
/// اللي بتتخفي من إعدادات Serilog، فاللوج يبقى مقري: كل سطر معلومة.
/// نبضات SignalR وOPTIONS وفحص الصحة ما بتتسجلش أصلاً — دي مش
/// معلومة، دي زحمة. أحداث SignalR الفعلية بتتسجل عند البث نفسه.
/// المسار بس من غير query string: الـquery ممكن يشيل توكن أو كود تتبع.
/// </summary>
public class RequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (ShouldSkip(context))
        {
            await next(context);
            return;
        }

        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            var elapsedMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
            // الخطأ الحقيقي بيتسجل بسببه في ExceptionHandlingMiddleware،
            // فهنا سطر الطلب بس — من غير تكرار للاستثناء.
            logger.LogInformation(
                "{Method} {Path} -> {StatusCode} في {ElapsedMs:F0}ms",
                context.Request.Method,
                context.Request.Path.Value,
                context.Response.StatusCode,
                elapsedMs);
        }
    }

    private static bool ShouldSkip(HttpContext context)
    {
        if (HttpMethods.IsOptions(context.Request.Method))
            return true;

        var path = context.Request.Path;
        return path.StartsWithSegments("/hubs") ||
               path.StartsWithSegments("/health");
    }
}
