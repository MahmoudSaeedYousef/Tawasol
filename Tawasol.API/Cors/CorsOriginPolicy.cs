namespace Tawasol.API.Cors;

// قرار قبول Origin للمتصفح:
// - الأصول المضبوطة في Cors:AllowedOrigins مطابقة تامة (دومين الإنتاج مثلًا).
// - localhost و127.0.0.1 و::1 بأي بورت وبـhttp أو https، عشان Flutter Web
//   وNext.js في التطوير بيشتغلوا على بورت عشوائي كل مرة (مثال: localhost:49231)
//   وبيكلموا API الإنتاج. من غير ده الـpreflight بيرجع 204 من غير
//   Access-Control-Allow-Origin والمتصفح بيحجب كل الطلبات وSignalR negotiate.
// مفيش wildcard: أي دومين تاني مرفوض، فـAllowCredentials يفضل آمن.
public static class CorsOriginPolicy
{
    public static bool IsAllowed(string? origin, IReadOnlyCollection<string> configuredOrigins)
    {
        if (string.IsNullOrWhiteSpace(origin))
            return false;

        var normalized = origin.Trim().TrimEnd('/');

        foreach (var configured in configuredOrigins)
        {
            if (string.Equals(normalized, configured?.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return IsLoopbackOrigin(normalized);
    }

    private static bool IsLoopbackOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            return false;

        // Origin صالح شكله scheme://host[:port] بس: لا مسار ولا استعلام ولا userinfo.
        if (!string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || uri.AbsolutePath != "/")
            return false;

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return false;

        // Uri.Host بيرجع عنوان IPv6 بالأقواس: [::1]
        var host = uri.Host.Trim('[', ']');
        return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || host == "127.0.0.1"
            || host == "::1";
    }
}
