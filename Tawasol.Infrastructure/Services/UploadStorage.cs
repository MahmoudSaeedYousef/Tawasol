using Microsoft.Extensions.Configuration;

namespace Tawasol.Infrastructure.Services;

// مكان تخزين الملفات المرفوعة: خارج wwwroot، فلا يقدمها الخادم كملفات ثابتة عامة.
// الافتراضي <ContentRoot>/App_Data/uploads، ويُغيَّر بـ Storage:UploadsPath (مسار مطلق أو نسبي لمجلد المشروع).
public static class UploadStorage
{
    public static string GetRoot(IConfiguration configuration, string contentRootPath)
    {
        var configured = configuration["Storage:UploadsPath"];
        var root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(contentRootPath, "App_Data", "uploads")
            : Path.IsPathRooted(configured) ? configured : Path.Combine(contentRootPath, configured);
        return Path.GetFullPath(root);
    }

    // يحوّل مساراً نسبياً (مثل cases/abc.jpg) إلى مسار كامل داخل الجذر، أو null لو حاول الخروج منه
    public static string? Resolve(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Contains('\\') || relativePath.Contains('\0'))
            return null;

        var full = Path.GetFullPath(Path.Combine(root, relativePath));
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
    }

    // ينقل الملفات القديمة من wwwroot/uploads إلى المكان الجديد (مرة واحدة، آمن للتكرار). يرجع عدد الملفات المنقولة.
    public static int MigrateLegacyFiles(string webRootPath, string root)
    {
        var legacy = Path.Combine(webRootPath, "uploads");
        if (!Directory.Exists(legacy)) return 0;

        Directory.CreateDirectory(root);
        var moved = 0;
        foreach (var file in Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(legacy, file);
            var target = Path.Combine(root, relative);
            if (File.Exists(target)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target);
            moved++;
        }
        return moved;
    }
}
