using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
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
    // كل الملفات تحتاج توكن دخول، وكل ملف بيتفحص صاحبه: الحكيم، أو صاحب الحالة، أو صاحب التبرع، أو الباحث المعني.
    public static void MapFileEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/files/{**path}", Serve).WithName("GetFile").RequireAuthorization();
        app.MapGet("/uploads/{**path}", Serve).ExcludeFromDescription().RequireAuthorization();
    }

    private static async Task<IResult> Serve(string path, HttpContext context, IConfiguration config,
        IWebHostEnvironment env, IFileAccessService fileAccess)
    {
        var extension = Path.GetExtension(path);
        if (!ContentTypes.TryGetValue(extension, out var contentType))
            return Results.NotFound();

        var userIdClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid? userId = Guid.TryParse(userIdClaim, out var parsedUserId) ? parsedUserId : null;
        var role = context.User.IsInRole(CaseAccess.HakimRole) ? CaseAccess.HakimRole
            : context.User.IsInRole(CaseAccess.ResearcherRole) ? CaseAccess.ResearcherRole
            : null;

        if (!await fileAccess.CanReadAsync(path, userId, role, context.RequestAborted))
            return Results.Forbid();

        var root = UploadStorage.GetRoot(config, env.ContentRootPath);
        var fullPath = UploadStorage.Resolve(root, path);
        if (fullPath == null || !File.Exists(fullPath))
            return Results.NotFound();

        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Cache-Control"] = "private, max-age=3600";
        return Results.File(fullPath, contentType, enableRangeProcessing: true);
    }
}
