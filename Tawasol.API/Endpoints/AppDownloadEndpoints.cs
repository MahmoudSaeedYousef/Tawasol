using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.Sharing;

namespace Tawasol.API.Endpoints;

// تحميل تطبيق واصل من سيرفرنا: /download/wasel.apk
// بديل Google Drive اللي بيفرض صفحة تحذير على الملفات التنفيذية الكبيرة.
// الملف بيعيش على السيرفر بره صورة الحاوية (volume ./downloads في compose.yaml)
// وبيترفع بأمر make upload-apk-server من مشروع الموبايل، فكل نشر جديد
// للباك إند ما بيمسحش الـAPK ولا بيحتاج إعادة رفع.
public static class AppDownloadEndpoints
{
    public static void MapAppDownloadEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(AppDownload.Route, (
                HttpContext http,
                IConfiguration configuration,
                IWebHostEnvironment environment) =>
            {
                var path = AppDownload.ResolvePath(
                    configuration["AppDownload:ApkPath"], environment.ContentRootPath);

                // لسه ما اترفعش على السيرفر: 404 نضيف، وصفحة المشاركة
                // في الحالة دي بترجع لرابط Drive كاحتياطي
                if (!AppDownload.IsAvailable(path))
                    return Results.NotFound();

                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                // نسخة واحدة بتستبدل نفسها، فكاش قصير بس عشان النسخة
                // الجديدة توصل بسرعة بعد كل رفع
                http.Response.Headers.CacheControl = "public, max-age=300";

                // Range مدعوم عشان التحميل يكمل لو النت قطع في النص
                return Results.File(
                    path,
                    AppDownload.ContentType,
                    AppDownload.FileName,
                    enableRangeProcessing: true);
            })
            .AllowAnonymous()
            .RequireRateLimiting("public-media")
            .ExcludeFromDescription()
            .WithName("AppDownload");
    }
}
