using Microsoft.Extensions.Logging;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Infrastructure.Services;

// تنفيذ طابور حذف الملفات: بيشتغل بعد الـ commit مباشرة، وبيتعاد من الجوب
// لو الملف كان مقفول أو التخزين كان واقع.
public class PendingFileCleanupService(
    IPendingFileDeletionRepository pendingFileDeletionRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork,
    ILogger<PendingFileCleanupService> logger) : IFileCleanupService
{
    public async Task<FileCleanupResult> ProcessPendingAsync(int batchSize = 200, Guid? caseId = null, CancellationToken ct = default)
    {
        var batch = await pendingFileDeletionRepository.GetBatchAsync(batchSize, caseId, ct);
        if (batch.Count == 0)
            return new FileCleanupResult(0, 0);

        var deleted = 0;
        var failed = 0;
        var done = new List<PendingFileDeletion>();

        foreach (var item in batch)
        {
            try
            {
                // DeleteFile بيتأكد من وجود الملف الأول، فالتكرار آمن
                fileService.DeleteFile(item.FilePath);
                done.Add(item);
                deleted++;
            }
            catch (Exception ex)
            {
                item.MarkAttempt(ex.Message);
                failed++;
                logger.LogWarning(ex, "تعذر حذف الملف {Path} (محاولة {Attempts})", item.FilePath, item.Attempts);
            }
        }

        if (done.Count > 0)
            pendingFileDeletionRepository.RemoveRange(done);

        // الحفظ بيتم في الحالتين: الصفوف الناجحة بتتشال، والفاشلة بتاخد Attempts + سبب
        await unitOfWork.SaveChangesAsync(ct);

        return new FileCleanupResult(deleted, failed);
    }
}
