using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Infrastructure.Services;

public class LocalFileService : IFileService
{
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly string[] _allowedExtensions = { ".jpg", ".jpeg", ".png", ".pdf" };
    private readonly UploadsOptions _uploads;

    public LocalFileService(
        IWebHostEnvironment environment,
        IConfiguration configuration,
        IOptions<UploadsOptions> uploadsOptions)
    {
        _environment = environment;
        _configuration = configuration;
        _uploads = uploadsOptions.Value;
    }

    // الملفات تُخزَّن خارج wwwroot (انظر UploadStorage)، وتُقدَّم من نقطة محمية. الرابط المحفوظ في الداتابيز يبقى /uploads/...
    private string UploadsRoot => UploadStorage.GetRoot(_configuration, _environment.ContentRootPath);

    // يتحقق من أن بداية الملف (Magic Bytes) تطابق الامتداد: ملف تنفيذي مُعاد تسميته .jpg يُرفض
    private static bool HasValidSignature(Stream stream, string extension)
    {
        var header = new byte[8];
        var read = stream.Read(header, 0, header.Length);
        stream.Position = 0;

        return extension switch
        {
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                      && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".pdf" => read >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46,
            _ => false
        };
    }

    public async Task<string> SaveFileAsync(Stream fileStream, string fileName, string folderName, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!_allowedExtensions.Contains(extension))
            throw new DomainException($"Invalid file extension: {extension}");

        // الحد بيجي من إعدادات Uploads: الصور على ImageMaxBytes والـ pdf على DocumentMaxBytes.
        // الحجم مش معروف دايماً للـ stream، فالفحص بيتم لو الـ stream قابل للـ seek.
        var limit = _uploads.MaxBytesFor(extension);
        if (fileStream.CanSeek && fileStream.Length > limit)
            throw new DomainException(UploadsOptions.TooLargeMessage(extension, limit));

        if (fileStream.CanSeek && !HasValidSignature(fileStream, extension))
            throw new DomainException("File content does not match its extension.");

        var uploadsFolder = UploadStorage.Resolve(UploadsRoot, folderName)
            ?? throw new DomainException("Invalid upload folder.");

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

            // الامتداد من القائمة المسموحة فقط، والحجم، ومطابقة المحتوى للامتداد
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!_allowedExtensions.Contains(extension))
                throw new DomainException($"Invalid file extension: {extension}");

            var limit = _uploads.MaxBytesFor(extension);
            if (file.Length > limit)
                throw new DomainException(UploadsOptions.TooLargeMessage(extension, limit));

            await using (var checkStream = file.OpenReadStream())
            {
                // OpenReadStream قد لا يدعم Position، فننسخ البداية فقط
                var header = new byte[8];
                var read = await checkStream.ReadAsync(header.AsMemory(0, header.Length));
                using var headerStream = new MemoryStream(header, 0, read);
                if (!HasValidSignature(headerStream, extension))
                    throw new DomainException("File content does not match its extension.");
            }

            // تحديد مسار الـ uploads (خارج wwwroot)
            var uploadsFolder = UploadStorage.Resolve(UploadsRoot, subFolder)
                ?? throw new DomainException("Invalid upload folder.");
    
            // إنشاء الفولدر لو مش موجود (هنا هيخلق الـ wwwroot والـ uploads مع بعض لو مش موجودين)
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            // توليد اسم فريد للملف عشان نمنع التكرار (Unique Name)
            // الاسم من الخادم فقط (Guid + الامتداد المسموح)، لا من اسم الملف القادم من العميل
            var fileName = $"{Guid.NewGuid()}{extension}";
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

    // حفظ بفحص البصمة: النوع من محتوى الملف، والامتداد المحفوظ هو اللي اتكشف.
    // كده صورة JPEG اتبعتت باسم .png بتتحفظ .jpg ونوعها image/jpeg،
    // وملف مش صورة ولا PDF بيترفض برسالة واضحة.
    public async Task<SavedFile> SaveSniffedFileAsync(Stream fileStream, string fileName, string folderName, CancellationToken ct = default)
    {
        var detected = await FileSignature.DetectAsync(fileStream, ct)
            ?? throw new DomainException("Unsupported file content");

        var extension = detected.Extension;

        // الحد بيتحدد من النوع الحقيقي، مش من الامتداد اللي في اسم الملف
        var limit = _uploads.MaxBytesFor(extension);
        if (fileStream.CanSeek && fileStream.Length > limit)
            throw new DomainException(UploadsOptions.TooLargeMessage(extension, limit));

        var uploadsFolder = UploadStorage.Resolve(UploadsRoot, folderName)
            ?? throw new DomainException("Invalid upload folder.");

        if (!Directory.Exists(uploadsFolder))
            Directory.CreateDirectory(uploadsFolder);

        var uniqueFileName = $"{Guid.NewGuid()}{extension}";
        var filePath = Path.Combine(uploadsFolder, uniqueFileName);

        if (fileStream.CanSeek) fileStream.Position = 0;

        using (var stream = new FileStream(filePath, FileMode.Create))
        {
            await fileStream.CopyToAsync(stream, ct);
        }

        return new SavedFile($"/uploads/{folderName}/{uniqueFileName}", detected.ContentType);
    }

    public void DeleteFile(string filePath)
    {
        // المسار المحفوظ بصيغة /uploads/<folder>/<name>: نحذف البادئة ونحل المسار داخل الجذر فقط
        var relative = filePath.TrimStart('/');
        if (relative.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase))
            relative = relative.Substring("uploads/".Length);

        var fullPath = UploadStorage.Resolve(UploadsRoot, relative);
        if (fullPath != null && File.Exists(fullPath))
            File.Delete(fullPath);
    }
}
