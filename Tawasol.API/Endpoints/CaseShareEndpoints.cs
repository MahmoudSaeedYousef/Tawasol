using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Sharing;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.API.Endpoints;

// صفحة مشاركة الحالة: لينك عام برّه /api، من غير أي تسجيل دخول.
// الموبايل بيشارك اللينك ده، ولما حد يفتحه الصفحة بتحاول تفتح التطبيق على الحالة،
// ولو التطبيق مش متسطب بتقول له ينزّله.
public static class CaseShareEndpoints
{
    private const string HtmlContentType = "text/html; charset=utf-8";

    public static void MapCaseShareEndpoints(this IEndpointRouteBuilder app)
    {
        // تحقق ملكية الدومين لأندرويد App Links: من غير الملف ده اللينك
        // بيفتح المتصفح بدل التطبيق حتى لو التطبيق متسطب.
        // بصمات شهادة التوقيع من الإعدادات AppLinks:AndroidSha256Fingerprints
        // (قيم مفصولة بفواصل)، ولو فاضية بيرجع قائمة فاضية من غير ما يكسر حاجة.
        app.MapGet("/.well-known/assetlinks.json", (IConfiguration configuration) =>
            {
                var fingerprints = (configuration["AppLinks:AndroidSha256Fingerprints"] ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var statements = fingerprints.Select(fp => new
                {
                    relation = new[] { "delegate_permission/common.handle_all_urls" },
                    target = new
                    {
                        @namespace = "android_app",
                        package_name = "com.tawasol.app",
                        sha256_cert_fingerprints = new[] { fp }
                    }
                });
                return Results.Json(statements);
            })
            .AllowAnonymous()
            .ExcludeFromDescription()
            .WithName("AndroidAssetLinks");

        // المسار عام بالكامل: مفيش [Authorize] ولا RequireAuthorization،
        // وAllowAnonymous صريحة عشان لو أي سياسة مصادقة عامة اتضافت بعدين الصفحة تفضل مفتوحة.
        app.MapGet("/c/{id}", async (
                string id,
                HttpContext http,
                ICaseRepository caseRepository,
                IConfiguration configuration,
                IWebHostEnvironment environment,
                CancellationToken ct) =>
            {
                if (!Guid.TryParse(id, out var caseId))
                    return Results.Content(CaseSharePage.RenderNotFound(), HtmlContentType,
                        statusCode: StatusCodes.Status404NotFound);

                var @case = await caseRepository.GetWithAttachmentsAsync(caseId, ct);

                // نفس قاعدة الزائر: الحالة لازم تكون منشورة وفي مرحلة عامة،
                // وأي حالة تانية بتتعامل كإنها مش موجودة (مش 403) عشان ما نأكدش وجودها.
                if (@case is null || !@case.IsPublished || @case.IsAwaitingIdentity
                    || !CaseAccess.PublicStatuses.Contains(@case.Status))
                    return Results.Content(CaseSharePage.RenderNotFound(), HtmlContentType,
                        statusCode: StatusCodes.Status404NotFound);

                // العنوان اللي بيتحط في og:url وcanonical: من الطلب نفسه، فيبقى صح
                // ورا الوكيل العكسي كمان (الـForwardedHeaders مضبوطة فوق)
                var pageUrl = $"{http.Request.Scheme}://{http.Request.Host}/c/{caseId:D}";

                var info = new CaseShareInfo(
                    caseId,
                    @case.Title,
                    @case.Description,
                    @case.TargetAmount,
                    @case.CollectedAmount,
                    @case.Status);

                // الصفحة بتتغير مع كل تبرع، فمنع التخزين عند الوسطاء
                http.Response.Headers.CacheControl = "no-store";

                // صورة المعاينة (og:image) بتيجي من مسار الصورة العام، وممكن تكون
                // صورة الحالة نفسها أو الصورة الافتراضية بلون البراند
                var image = CaseShareImageEndpoints.DescribeImage(@case, pageUrl, configuration, environment);

                // رابط تحميل التطبيق: سيرفرنا أولًا (/download/wasel.apk) لو الـAPK
                // مرفوع عليه، عشان Drive بيفرض صفحة تحذير على الملفات التنفيذية
                // الكبيرة. قبل أول رفع على السيرفر بنرجع لرابط Drive كاحتياطي
                // (المعرّف من AppDownload:GoogleDriveFileId)، ولو الاتنين مش
                // موجودين الزرار ما بيظهرش والصفحة ما بتتكسرش.
                var apkPath = AppDownload.ResolvePath(
                    configuration["AppDownload:ApkPath"], environment.ContentRootPath);
                var downloadUrl = AppDownload.PreferredDownloadUrl(
                    AppDownload.IsAvailable(apkPath),
                    configuration["AppDownload:GoogleDriveFileId"]);

                return Results.Content(
                    CaseSharePage.Render(info, pageUrl, image, downloadUrl), HtmlContentType);
            })
            .AllowAnonymous()
            // المسار عام، فمحدود بمعدل طلبات لكل عميل (فيسبوك وواتساب بيقروا الصفحة مرة)
            .RequireRateLimiting("public-read")
            .ExcludeFromDescription()
            .WithName("CaseSharePage");
    }
}
