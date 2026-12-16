using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Infrastructure.Services;

// كل رفع بيعدي من هنا، فده مكان تجريد EXIF/الموقع من الصور قبل ما تتخزن:
// صورة البطاقة والصور العامة والإيصالات المصورة كلها بتتخزن من غير بيانات
// وصفية، من غير إعادة ترميز فالجودة والأبعاد مابيتغيروش. الـPDF مايتلمسش.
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

    // بيقرا الملف كله بسقف: لو عدّى الحد بيترفض قبل ما يتحفظ أي حاجة.
    // القراءة بسقف مهمة للـstream اللي طوله مش معروف، عشان مايتقراش ملف ضخم كله.
    private async Task<byte[]> ReadCappedAsync(Stream stream, long limit, string extension, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), ct)) > 0)
        {
            if (buffer.Length + read > limit)
                throw new DomainException(UploadsOptions.TooLargeMessage(extension, limit));

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    // البصمة لازم تطابق الامتداد المعلن: ملف تنفيذي مُعاد تسميته .jpg يُرفض
    private static void EnsureSignatureMatches(byte[] data, string extension)
    {
        var detected = FileSignature.Detect(data);
        var matches = extension switch
        {
            ".jpg" or ".jpeg" => detected?.Extension == ".jpg",
            ".png" => detected?.Extension == ".png",
            ".pdf" => detected?.Extension == ".pdf",
            _ => false
        };

        if (!matches)
            throw new DomainException("File content does not match its extension.");
    }

    // كتابة الملف بعد تجريد البيانات الوصفية من الصور. الاسم من الخادم فقط
    // (Guid + الامتداد المسموح)، لا من اسم الملف القادم من العميل.
    private async Task<string> WriteAsync(byte[] data, string extension, string folderName, CancellationToken ct)
    {
        var uploadsFolder = UploadStorage.Resolve(UploadsRoot, folderName)
            ?? throw new DomainException("Invalid upload folder.");

        if (!Directory.Exists(uploadsFolder))
            Directory.CreateDirectory(uploadsFolder);

        var uniqueFileName = $"{Guid.NewGuid()}{extension}";
        var filePath = Path.Combine(uploadsFolder, uniqueFileName);

        await File.WriteAllBytesAsync(filePath, ImageMetadataStripper.Strip(data), ct);

        return $"/uploads/{folderName}/{uniqueFileName}";
    }

    public async Task<string> SaveFileAsync(Stream fileStream, string fileName, string folderName, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!_allowedExtensions.Contains(extension))
            throw new DomainException($"Invalid file extension: {extension}");

        // الحد بيجي من إعدادات Uploads: الصور على ImageMaxBytes والـ pdf على DocumentMaxBytes.
        var limit = _uploads.MaxBytesFor(extension);
        if (fileStream.CanSeek && fileStream.Length > limit)
            throw new DomainException(UploadsOptions.TooLargeMessage(extension, limit));

        if (fileStream.CanSeek) fileStream.Position = 0;
        var data = await ReadCappedAsync(fileStream, limit, extension, ct);
        EnsureSignatureMatches(data, extension);

        return await WriteAsync(data, extension, folderName, ct);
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

            await using var stream = file.OpenReadStream();
            var data = await ReadCappedAsync(stream, limit, extension, CancellationToken.None);
            EnsureSignatureMatches(data, extension);

            // إرجاع المسار النسبي عشان يتحفظ في الداتابيز
            return await WriteAsync(data, extension, subFolder, CancellationToken.None);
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
        // النوع لسه مش معروف، فالسقف الأولي هو الأكبر بين حد الصورة وحد المستند،
        // وبعد البصمة الحد الحقيقي حسب النوع المكتشف هو اللي بيتحكم.
        var readCap = Math.Max(_uploads.ImageMaxBytes, _uploads.DocumentMaxBytes);
        if (fileStream.CanSeek) fileStream.Position = 0;
        var data = await ReadCappedAsync(fileStream, readCap, ".pdf", ct);

        var detected = FileSignature.Detect(data)
            ?? throw new DomainException("Unsupported file content");

        var extension = detected.Extension;
        var limit = _uploads.MaxBytesFor(extension);
        if (data.Length > limit)
            throw new DomainException(UploadsOptions.TooLargeMessage(extension, limit));

        var path = await WriteAsync(data, extension, folderName, ct);
        return new SavedFile(path, detected.ContentType);
    }

    public void DeleteFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;

        // المسار المحفوظ بصيغة /uploads/<folder>/<name>: نحذف البادئة ونحل المسار داخل الجذر فقط
        var relative = filePath.TrimStart('/');
        if (relative.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase))
            relative = relative.Substring("uploads/".Length);

        var fullPath = UploadStorage.Resolve(UploadsRoot, relative);
        if (fullPath != null && File.Exists(fullPath))
            File.Delete(fullPath);
    }
}
