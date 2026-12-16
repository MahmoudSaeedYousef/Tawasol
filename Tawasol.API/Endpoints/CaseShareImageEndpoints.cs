using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Sharing;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Services;

namespace Tawasol.API.Endpoints;

// صورة الحالة اللي بتغذي og:image في صفحة المشاركة.
// فيسبوك وواتساب بيجيبوا الصورة من غير توكن، فالمسار عام بنفس قواعد ظهور الحالة:
// منشورة وفي مرحلة عامة، وإلا 404.
// الصورة الافتراضية للحالة (اللي عليها النجمة) بس — صور الإثبات والإيصالات
// عمرها ما بتتقدم من هنا.
public static class CaseShareImageEndpoints
{
    // أنواع الصور اللي مسموح تتقدم من المسار العام
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png"
    };

    // أول بايتات بنقراها من الصورة عشان نعرف أبعادها (كفاية لأي هيدر JPEG/PNG)
    private const int DimensionProbeBytes = 64 * 1024;

    public static void MapCaseShareImageEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/c/{id}/image", Image)
            .AllowAnonymous()
            .RequireRateLimiting("public-media")
            .ExcludeFromDescription()
            .WithName("CaseShareImage");

        // صور الحالة للزائر: صورة واحدة بمعرّفها، على نفس قواعد ظهور الحالة.
        // ده بديل المسار المحمي /uploads/... اللي الزائر ما يقدرش يقراه.
        app.MapGet("/c/{id}/images/{attachmentId}", PublicCaseImage)
            .AllowAnonymous()
            .RequireRateLimiting("public-media")
            .ExcludeFromDescription()
            .WithName("CaseShareAttachmentImage");
    }

    // بيانات الصورة لصفحة المشاركة: رابط مطلق + أبعاد حقيقية.
    // لو الحالة مفيهاش صورة (أو مرفقها مش صورة) بنستخدم الصورة الافتراضية بلون البراند.
    public static CaseShareImageInfo DescribeImage(
        Case @case,
        string pageUrl,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var attachment = PublicImage(@case);
        var fullPath = attachment is null ? null : ResolveStoredPath(configuration, environment, attachment.FilePath);
        var contentType = fullPath is null ? null : ContentTypes.GetValueOrDefault(Path.GetExtension(fullPath));
        var dimensions = fullPath is null || contentType is null || !File.Exists(fullPath)
            ? null
            : TryReadDimensions(fullPath);

        if (attachment is null || dimensions is null)
            return BrandImageInfo(pageUrl);

        // نسخة الصورة في الرابط بتتغير مع تغيير الصورة نفسها، عشان فيسبوك مايفضلش
        // معلّق على معاينة قديمة بعد ما الحكيم يغيّر الصورة
        return new CaseShareImageInfo(
            $"{pageUrl}/image?v={attachment.Id:N}",
            contentType!,
            dimensions.Value.Width,
            dimensions.Value.Height,
            IsCaseImage: true);
    }

    private static async Task<IResult> Image(
        string id,
        HttpContext http,
        ICaseRepository caseRepository,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        CancellationToken ct)
    {
        if (!Guid.TryParse(id, out var caseId))
            return Results.NotFound();

        var @case = await caseRepository.GetWithAttachmentsAsync(caseId, ct);

        if (!IsPublicCase(@case))
            return Results.NotFound();

        var attachment = PublicImage(@case);
        var fullPath = attachment is null ? null : ResolveStoredPath(configuration, environment, attachment.FilePath);
        var contentType = fullPath is null ? null : ContentTypes.GetValueOrDefault(Path.GetExtension(fullPath));

        if (fullPath is null || contentType is null || !File.Exists(fullPath))
            return BrandImageResult();

        // فيسبوك بيكاش الصورة، فبنسمح للوسيط بكاش يوم، وبنبعت ETag ووقت آخر تعديل
        // عشان لو الصورة اتغيرت تتجاب من جديد بدل النسخة القديمة
        var file = new FileInfo(fullPath);
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        http.Response.Headers.CacheControl = "public, max-age=86400";

        return Results.File(
            fullPath,
            contentType,
            lastModified: new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue(
                $"\"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}\""),
            enableRangeProcessing: false);
    }

    // صورة مرفق للحالة، للزائر: بترجع الصور العادية بس.
    // مش الـPDF، ومش الأصل المطموس (المسار المحفوظ هو النسخة المطموسة بس)،
    // ومش صور الإثبات ولا الإيصالات ولا مستندات الهوية (دي في جداول تانية أصلاً).
    private static async Task<IResult> PublicCaseImage(
        string id,
        string attachmentId,
        HttpContext http,
        ICaseRepository caseRepository,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        CancellationToken ct)
    {
        if (!Guid.TryParse(id, out var caseId) || !Guid.TryParse(attachmentId, out var imageId))
            return Results.NotFound();

        var @case = await caseRepository.GetWithAttachmentsAsync(caseId, ct);

        // حالة مش موجودة أو مش عامة: 404 (مش 403) عشان ما نأكدش وجودها
        if (!IsPublicCase(@case))
            return Results.NotFound();

        // المرفق لازم يكون تابع للحالة دي نفسه، وصورة عرض بس:
        // مستند الإثبات عمره ما يتقدم من المسار العام حتى بمعرّفه.
        var attachment = @case!.Attachments.FirstOrDefault(
            a => a.Id == imageId && a.IsImage && a.IsDisplay);
        var fullPath = attachment is null ? null : ResolveStoredPath(configuration, environment, attachment.FilePath);
        var contentType = fullPath is null ? null : ContentTypes.GetValueOrDefault(Path.GetExtension(fullPath));

        if (fullPath is null || contentType is null || !File.Exists(fullPath))
            return Results.NotFound();

        var file = new FileInfo(fullPath);
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        http.Response.Headers.CacheControl = "public, max-age=86400";

        return Results.File(
            fullPath,
            contentType,
            lastModified: new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue(
                $"\"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}\""),
            enableRangeProcessing: false);
    }

    // الحالة مسموح تتعرض للزائر: منشورة ومرحلتها عامة
    private static bool IsPublicCase(Case? @case) =>
        @case is not null && @case.IsPublished && !@case.IsAwaitingIdentity
        && CaseAccess.PublicStatuses.Contains(@case.Status);

    private static CaseShareImageInfo BrandImageInfo(string pageUrl) =>
        new($"{pageUrl}/image?v=brand", "image/png", CaseShareImage.Width, CaseShareImage.Height);

    private static IResult BrandImageResult()
    {
        var png = CaseShareImage.BrandPng();

        return Results.Bytes(
            png,
            "image/png",
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"brand-{png.Length:x}\""));
    }

    // صورة الغلاف العامة: صورة عرض بس (ResolveDefaultAttachment
    // بيستثني مستندات الإثبات أصلاً، والفحص هنا تأكيد تاني).
    private static CaseAttachment? PublicImage(Case @case) =>
        @case.ResolveDefaultAttachment() is { } attachment
        && attachment.IsImage && attachment.IsDisplay ? attachment : null;

    private static (int Width, int Height)? TryReadDimensions(string fullPath)
    {
        try
        {
            using var stream = File.OpenRead(fullPath);
            var buffer = new byte[(int)Math.Min(stream.Length, DimensionProbeBytes)];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);

            return CaseShareImage.TryReadDimensions(buffer.AsSpan(0, read));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // المسار المحفوظ في الداتابيز بصيغة /uploads/<folder>/<name>: بيتحوّل لمسار
    // كامل جوه جذر التخزين بس (UploadStorage.Resolve بيمنع الخروج برّه)
    private static string? ResolveStoredPath(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        string storedPath)
    {
        var relative = storedPath.TrimStart('/');
        if (relative.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase))
            relative = relative["uploads/".Length..];

        var root = UploadStorage.GetRoot(configuration, environment.ContentRootPath);

        return UploadStorage.Resolve(root, relative);
    }
}
