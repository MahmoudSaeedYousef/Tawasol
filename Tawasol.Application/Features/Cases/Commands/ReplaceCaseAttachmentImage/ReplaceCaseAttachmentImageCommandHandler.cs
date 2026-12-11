using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.ReplaceCaseAttachmentImage;

public class ReplaceCaseAttachmentImageCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService,
    IOptions<UploadsOptions> uploadsOptions)
    : IRequestHandler<ReplaceCaseAttachmentImageCommand, Result<string>>
{
    // نفس حدود الرفع في إضافة المرفقات، بس الصور فقط.
    // الحجم من Uploads:ImageMaxBytes، والامتدادات هي المسموحة للصور.
    private readonly UploadsOptions _uploads = uploadsOptions.Value;
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png" };

    public async Task<Result<string>> Handle(ReplaceCaseAttachmentImageCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<string>.Failure("Case not found.");

        // معرّف فاضي مش مرفق: قبل كده كان بيلقط أول صورة في الحالة ويستبدلها
        if (request.AttachmentId == Guid.Empty)
            return Result<string>.Failure("Attachment not found.");

        var attachment = @case.Attachments.FirstOrDefault(a => a.Id == request.AttachmentId);
        if (attachment == null)
            return Result<string>.Failure("Attachment not found.");

        // الطمس على الصور بس، مش على ملفات الـ PDF.
        if (string.IsNullOrEmpty(attachment.FileType)
            || !attachment.FileType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return Result<string>.Failure("الطمس بيتم على الصور بس.");

        if (!TryValidate(request.File, out var validationError))
            return Result<string>.Failure(validationError!);

        // الملف الجديد بيتحفظ باسم جديد دايماً (GUID جوه SaveFileAsync)، فالرابط
        // بيتغيّر والكاش مش هيفضل يعرض الصورة القديمة.
        var newPath = await fileService.SaveFileAsync(request.File.Stream, request.File.FileName, "cases", ct);

        var replaced = @case.TryReplaceAttachment(
            request.AttachmentId, request.File.FileName, newPath, request.File.ContentType, out var pathToDelete);

        if (!replaced)
        {
            // مستحيل عملياً بعد الفحص فوق، بس بنمسح الملف الجديد عشان مايفضلش يتيم.
            fileService.DeleteFile(newPath);
            return Result<string>.Failure("Attachment not found.");
        }

        await unitOfWork.SaveChangesAsync(ct);

        // الرابط الجديد بيمشي في نفس حدث إضافة المرفق، فأي شاشة بتعيد الجلب.
        await caseUpdateService.NotifyCaseAttachmentAddedAsync(
            @case.Id,
            attachment.Id,
            newPath,
            attachment.FileName,
            attachment.FileType,
            attachment.UploadDate);

        // بعد نجاح الحفظ فقط: الأصل الأول بيتحفظ على السيرفر كمرجع للحكيم،
        // فاللي بيتمسح هنا هو النسخة المطموسة القديمة (لو الحكيم طمس تاني)،
        // ومفيش حاجة بتتمسح أول مرة.
        if (!string.IsNullOrEmpty(pathToDelete))
            fileService.DeleteFile(pathToDelete);

        return Result<string>.Success(newPath, "تم استبدال الصورة بالنسخة المطموسة.");
    }

    private bool TryValidate(FileModel file, out string? error)
    {
        error = null;

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension))
        {
            error = $"نوع الملف مش مسموح ({extension}). المسموح: jpg و jpeg و png.";
            return false;
        }

        var contentType = (file.ContentType ?? string.Empty).ToLowerInvariant();
        if (!contentType.StartsWith("image/", StringComparison.Ordinal))
        {
            error = "نوع المحتوى مش مطابق لنوع الملف.";
            return false;
        }

        if (file.Stream.CanSeek && file.Stream.Length == 0)
        {
            error = "الصورة فاضية.";
            return false;
        }

        var limit = _uploads.MaxBytesFor(extension);
        if (file.Stream.CanSeek && file.Stream.Length > limit)
        {
            error = UploadsOptions.TooLargeMessage(extension, limit);
            return false;
        }

        return true;
    }
}
