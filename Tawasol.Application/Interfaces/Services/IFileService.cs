using Microsoft.AspNetCore.Http;

namespace Tawasol.Application.Interfaces.Services;

public interface IFileService
{
    // حفظ بفحص البصمة: النوع والامتداد بيتحددوا من محتوى الملف نفسه،
    // واسم الملف والـContent-Type اللي جايين من العميل مش مؤثرين.
    Task<SavedFile> SaveSniffedFileAsync(Stream fileStream, string fileName, string folderName, CancellationToken ct = default);

    Task<string> SaveFileAsync(IFormFile file, string subFolder);
    Task<string> SaveFileAsync(Stream fileStream, string fileName, string folderName, CancellationToken ct = default);

    void DeleteFile(string filePath);
}
