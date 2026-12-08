using System.Diagnostics;
using System.Security.Claims;

namespace Tawasol.API.Middleware;

/// <summary>
/// الحقول اللي بتتكتب في جدول اللوج. أسماء الخصائص لازم تطابق أسماء الأعمدة في إعداد Serilog.
/// مفيش نص حر ولا stack هنا: دول بيروحوا للملف والكونسول بس.
/// </summary>
internal static class ErrorLogFields
{
    // علامة على الطلب إنه اتسجل بالفعل، عشان السطر ما يتكررش
    public const string AlreadyLoggedKey = "__error_logged";

    public const string ExceptionCategory = "Exception";
    public const string HttpErrorCategory = "HttpError";
    public const string BusinessFailureCategory = "BusinessFailure";

    public const string Template =
        "فشل طلب {Category} {Method} {Path} {StatusCode} {DurationMs} {TraceId} {UserId} {UserRole}";

    public static object?[] Build(HttpContext context, string category, long startedAt) =>
    [
        category,
        context.Request.Method,
        Truncate(context.Request.Path.Value, 400),
        context.Response.StatusCode,
        (int)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
        Truncate(Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier, 64),
        Truncate(context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value, 64),
        Truncate(context.User?.FindFirst(ClaimTypes.Role)?.Value, 32)
    ];

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
