using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Infrastructure.Services;

public class LocalFileService : IFileService
{
    private readonly IWebHostEnvironment _environment;
    private readonly string[] _allowedExtensions = { ".jpg", ".jpeg", ".png", ".pdf" };
    private const long MaxFileSize = 5 * 1024 * 1024; // 5MB

    public LocalFileService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public async Task<string> SaveFileAsync(Stream fileStream, string fileName, string folderName, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!_allowedExtensions.Contains(extension))
            throw new Exception($"Invalid file extension: {extension}");

        // Attempt to check length if seekable, otherwise proceed (validation happened at API level)
        if (fileStream.CanSeek && fileStream.Length > MaxFileSize)
            throw new Exception("File size exceeds limit (5MB).");

        var rootPath = _environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        var uploadsFolder = Path.Combine(rootPath, "uploads", folderName);
        
        if (!Directory.Exists(uploadsFolder))
            Directory.CreateDirectory(uploadsFolder);

        var uniqueFileName = $"{Guid.NewGuid()}{extension}";
        var filePath = Path.Combine(uploadsFolder, uniqueFileName);

        using (var stream = new FileStream(filePath, FileMode.Create))
        {
            await fileStream.CopyToAsync(stream, ct);
        }

        return $"/uploads/{folderName}/{uniqueFileName}";
    }
    public async Task<string> SaveFileAsync(IFormFile? file, string subFolder)
    {
        try
        {
            if (file == null || file.Length == 0) return string.Empty;

            // ⚡ حزام الأمان: لو الـ WebRootPath بـ null، استخدم مجلد تشغيل التطبيق الحالي كبديل آمن
            var rootPath = _environment.WebRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot");
        
            // تحديد مسار الـ uploads
            var uploadsFolder = Path.Combine(rootPath, "uploads", subFolder);
    
            // إنشاء الفولدر لو مش موجود (هنا هيخلق الـ wwwroot والـ uploads مع بعض لو مش موجودين)
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            // توليد اسم فريد للملف عشان نمنع التكرار (Unique Name)
            var fileName = $"{Guid.NewGuid()}_{Path.GetFileName(file.FileName)}";
            var filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            // إرجاع المسار النسبي عشان يتحفظ في الداتابيز
            return $"/uploads/{subFolder}/{fileName}";
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            throw;
        }
    }

    public void DeleteFile(string filePath)
    {
        var rootPath = _environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        var fullPath = Path.Combine(rootPath, filePath.TrimStart('/'));
        if (File.Exists(fullPath))
            File.Delete(fullPath);
    }
}
