using Microsoft.AspNetCore.Hosting;
using Tawasol.Infrastructure.Services;

namespace Tawasol.API.Endpoints;

public static class FileEndpoints
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".pdf"] = "application/pdf"
    };

    // /api/files/{path}: المسار الأساسي المحمي.
    // /uploads/{path}: نفس المعالج، حتى تبقى الروابط القديمة المحفوظة في قاعدة البيانات تعمل بلا تعديل.
    // الملفات تحتاج توكن دخول، إلا لو ضُبط Uploads:AllowAnonymous=true (مؤقتاً فقط لحين تحديث التطبيق).
    public static void MapFileEndpoints(this IEndpointRouteBuilder app)
    {
        var config = app.ServiceProvider.GetRequiredService<IConfiguration>();
        var allowAnonymous = config.GetValue<bool>("Uploads:AllowAnonymous");

        var canonical = app.MapGet("/api/files/{**path}", Serve).WithName("GetFile");
        var legacy = app.MapGet("/uploads/{**path}", Serve).ExcludeFromDescription();

        if (!allowAnonymous)
        {
            canonical.RequireAuthorization();
            legacy.RequireAuthorization();
        }
    }

    private static IResult Serve(string path, HttpContext context, IConfiguration config, IWebHostEnvironment env)
    {
        var extension = Path.GetExtension(path);
        if (!ContentTypes.TryGetValue(extension, out var contentType))
            return Results.NotFound();

        var root = UploadStorage.GetRoot(config, env.ContentRootPath);
        var fullPath = UploadStorage.Resolve(root, path);
        if (fullPath == null || !File.Exists(fullPath))
            return Results.NotFound();

        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Cache-Control"] = "private, max-age=3600";
        return Results.File(fullPath, contentType, enableRangeProcessing: true);
    }
}
