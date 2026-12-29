using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

// إضافة الحكيم لمرفقات حالة موجودة: صور عرض (هو اللي بيظبط معرض
// الحالة)، بنوع مكتشف من محتوى الملف، وبحد إجمالي 10 ملفات للحالة،
// وتنظيف أي ملف اتكتب لو فشل اللي بعده أو الحفظ.
public class AddCaseAttachmentsCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService,
    IOptions<UploadsOptions> uploadsOptions)
    : IRequestHandler<AddCaseAttachmentsCommand, Result<bool>>
{
    // حدود الرفع من إعدادات Uploads، ومكانها واحد بدل ثوابت مكررة في كل handler
    private readonly UploadsOptions _uploads = uploadsOptions.Value;

    public async Task<Result<bool>> Handle(AddCaseAttachmentsCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("الحالة مش موجودة.");

        if (request.Files.Count == 0)
            return Result<bool>.Failure("مفيش ملفات في الطلب.");

        if (request.Files.Count > _uploads.MaxFilesPerRequest)
            return Result<bool>.Failure($"أقصى عدد ملفات في المرة الواحدة {_uploads.MaxFilesPerRequest}.");

        // حد الحالة الإجمالي: صور العرض ومستندات الإثبات مع بعض 10.
        if (@case.Attachments.Count + request.Files.Count > CreateCaseCommandValidator.MaxFiles)
            return Result<bool>.Failure(
                $"أقصى عدد ملفات للحالة {CreateCaseCommandValidator.MaxFiles} ملفات إجمالاً.");

        if (request.Files.Any(f => string.IsNullOrWhiteSpace(f.FileName)
            || (f.Stream.CanSeek && f.Stream.Length == 0)))
            return Result<bool>.Failure("فيه ملف فارغ في المرفقات؛ ارفع ملف سليم أو شيله.");

        var addedPaths = new List<string>();

        try
        {
            foreach (var file in request.Files)
            {
                // النوع والامتداد من محتوى الملف، مش من العميل
                var saved = await fileService.SaveSniffedFileAsync(
                    file.Stream, file.FileName, "cases", ct);
                addedPaths.Add(saved.Path);

                @case.AddAttachment(file.FileName, saved.Path, saved.ContentType,
                    CaseAttachmentKind.Display);
            }

            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DomainException ex)
        {
            DeleteSavedFiles(addedPaths);
            return Result<bool>.Failure(UploadErrors.ToArabic(ex));
        }
        catch
        {
            DeleteSavedFiles(addedPaths);
            throw;
        }

        foreach (var attachment in @case.Attachments.Where(a => addedPaths.Contains(a.FilePath)))
        {
            await caseUpdateService.NotifyCaseAttachmentAddedAsync(
                @case.Id, attachment.Id, attachment.FilePath, attachment.FileName, attachment.FileType, attachment.UploadDate);
        }

        // معرض الزائر وقوائم العامة (الغلاف ممكن يتغير)
        await caseUpdateService.NotifyCaseChangedAsync(
            @case.Id, "Attachments", CaseAccess.IsPubliclyVisible(@case));

        return Result<bool>.Success(true, "تمت إضافة المرفقات.");
    }

    private void DeleteSavedFiles(List<string> savedPaths)
    {
        foreach (var path in savedPaths)
        {
            try
            {
                fileService.DeleteFile(path);
            }
            catch
            {
                // التنظيف أحسن جهد: فشله ما يخبيش خطأ الإضافة الأصلي
            }
        }
    }
}
