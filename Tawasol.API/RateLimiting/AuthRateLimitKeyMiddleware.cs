using System.Text.Json;
using Tawasol.Application.Common.Security;

namespace Tawasol.API.RateLimiting;

// وسيط صغير بيجهّز مفتاح حد المحاولات لمسارات الدخول قبل ما وسيط
// الـrate limiter يشتغل: بيقرأ رقم الهاتف (login/register) أو رمز التجديد
// (refresh) من جسم الطلب، وبيخزن هاشهم بس في HttpContext.Items عشان
// تقسيم الحد يبقى لكل رقم/جلسة لوحده مش رقم واحد لكل المستخدمين.
// القيمة الأصلية ما بتتخزنش ولا بتتسجل في أي لوج، والجسم بيرجع لأوله
// بعد القراءة فربط النموذج في الـendpoint بيشتغل زي ما هو.
public sealed class AuthRateLimitKeyMiddleware(RequestDelegate next)
{
    public const string PhoneHashItemKey = "AuthRateLimit:PhoneHash";
    public const string RefreshTokenHashItemKey = "AuthRateLimit:RefreshTokenHash";

    // أجسام طلبات الدخول صغيرة بطبيعتها؛ أي جسم أكبر من كده مش هنقرأه
    // أصلاً وبنرجع للتقسيم بالعنوان بس.
    private const long MaxBodyBytes = 32 * 1024;

    public async Task InvokeAsync(HttpContext context)
    {
        var field = FieldFor(context);
        if (field is not null)
        {
            var value = await ReadJsonStringFieldAsync(context, field.Value.Name);
            if (!string.IsNullOrWhiteSpace(value))
            {
                if (field.Value.IsPhone)
                {
                    var normalized = AuthRateLimitKey.NormalizePhone(value);
                    if (normalized is not null)
                        context.Items[PhoneHashItemKey] = AuthRateLimitKey.Hash(normalized);
                }
                else
                {
                    context.Items[RefreshTokenHashItemKey] = AuthRateLimitKey.Hash(value);
                }
            }
        }

        await next(context);
    }

    private static (string Name, bool IsPhone)? FieldFor(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method)) return null;

        var path = context.Request.Path;
        if (path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/api/auth/register", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/api/auth/password-reset/request", StringComparison.OrdinalIgnoreCase))
            return ("phoneNumber", true);

        if (path.Equals("/api/auth/refresh", StringComparison.OrdinalIgnoreCase))
            return ("refreshToken", false);

        // الخروج بقى بالإبطال بالرمز نفسه (من غير access صالح)، فمفتاح
        // حدّه زي التجديد: عنوان + هاش رمز التجديد.
        if (path.Equals("/api/auth/logout", StringComparison.OrdinalIgnoreCase))
            return ("refreshToken", false);

        return null;
    }

    private static async Task<string?> ReadJsonStringFieldAsync(HttpContext context, string fieldName)
    {
        var request = context.Request;

        if (request.ContentLength is > MaxBodyBytes) return null;
        if (request.ContentType is null ||
            !request.ContentType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
            return null;

        request.EnableBuffering();
        try
        {
            using var reader = new StreamReader(request.Body, leaveOpen: true);
            var body = await reader.ReadToEndAsync(context.RequestAborted);
            if (string.IsNullOrWhiteSpace(body) || body.Length > MaxBodyBytes) return null;

            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, fieldName, StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.String)
                    return property.Value.GetString();
            }

            return null;
        }
        catch (JsonException)
        {
            // جسم مش JSON سليم: التقسيم هيرجع للعنوان، والـendpoint نفسه
            // هو اللي هيرد بخطأ الربط المعتاد.
            return null;
        }
        finally
        {
            if (request.Body.CanSeek)
                request.Body.Position = 0;
        }
    }
}
