using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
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
            return Result<string>.Failure("الحالة مش موجودة.");

        // معرّف فاضي مش مرفق: قبل كده كان بيلقط أول صورة في الحالة ويستبدلها
        if (request.AttachmentId == Guid.Empty)
            return Result<string>.Failure("المرفق مش موجود.");

        var attachment = @case.Attachments.FirstOrDefault(a => a.Id == request.AttachmentId);
        if (attachment == null)
            return Result<string>.Failure("المرفق مش موجود.");

        // الطمس على الصور بس، مش على ملفات الـ PDF.
        if (string.IsNullOrEmpty(attachment.FileType)
            || !attachment.FileType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return Result<string>.Failure("الطمس بيتم على الصور بس.");

        if (!TryValidate(request.File, out var validationError))
            return Result<string>.Failure(validationError!);

        // الملف الجديد بيتحفظ باسم جديد دايماً وبنوع مكتشف من محتواه،
        // فالرابط بيتغيّر والكاش مش هيفضل يعرض الصورة القديمة، ونوع
        // العميل ما يتحكمش في تصنيف الصورة.
        var newPath = string.Empty;
        string? pathToDelete;
        try
        {
            var saved = await fileService.SaveSniffedFileAsync(
                request.File.Stream, request.File.FileName, "cases", ct);
            newPath = saved.Path;

            if (!saved.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                fileService.DeleteFile(newPath);
                return Result<string>.Failure("النسخة المطموسة لازم تكون صورة (JPG أو PNG).");
            }

            var replaced = @case.TryReplaceAttachment(
                request.AttachmentId, request.File.FileName, newPath, saved.ContentType, out pathToDelete);

            if (!replaced)
            {
                // مستحيل عملياً بعد الفحص فوق، بس بنمسح الملف الجديد عشان مايفضلش يتيم.
                fileService.DeleteFile(newPath);
                return Result<string>.Failure("المرفق مش موجود.");
            }

            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DomainException ex)
        {
            if (!string.IsNullOrEmpty(newPath))
                fileService.DeleteFile(newPath);
            return Result<string>.Failure(UploadErrors.ToArabic(ex));
        }
        catch
        {
            if (!string.IsNullOrEmpty(newPath))
                fileService.DeleteFile(newPath);
            throw;
        }

        // الرابط الجديد بيمشي في حدث إضافة المرفق لصور العرض بس:
        // مستند الإثبات رابطه ما يتبثش لمجموعة الحالة.
        if (attachment.IsDisplay)
        {
            await caseUpdateService.NotifyCaseAttachmentAddedAsync(
                @case.Id,
                attachment.Id,
                newPath,
                attachment.FileName,
                attachment.FileType,
                attachment.UploadDate);
        }

        // إشارة إعادة جلب: العامة بس لو صورة عرض وحالة ظاهرة،
        // ومستند الإثبات إشارته داخلية بس
        await caseUpdateService.NotifyCaseChangedAsync(
            @case.Id, "Attachments",
            attachment.IsDisplay && CaseAccess.IsPubliclyVisible(@case));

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
