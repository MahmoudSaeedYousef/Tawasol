using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

public class AddCaseAttachmentsCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<AddCaseAttachmentsCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(AddCaseAttachmentsCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // التحقق قبل أي كتابة على الديسك: العدد والحجم والنوع.
        // من غيره، لو ملف اتقبل واللي بعده اترفض، الأول بيفضل على السيرفر
        // من غير ما يكون مربوط بحاجة (ملف يتيم).
        if (!TryValidate(request.Files, out var validationError))
            return Result<bool>.Failure(validationError!);

        var addedPaths = new List<string>();

        foreach (var file in request.Files)
        {
            
            var filePath = await fileService.SaveFileAsync(file.Stream, file.FileName, "cases", ct);
            
            // Log for debugging
            Console.WriteLine($">>> Saving attachment for Case: {@case.Id}");
            
            @case.AddAttachment(file.FileName, filePath, file.ContentType);
            addedPaths.Add(filePath);
        }

        try 
        {
            await unitOfWork.SaveChangesAsync(ct);

            foreach (var attachment in @case.Attachments.Where(a => addedPaths.Contains(a.FilePath)))
            {
                await caseUpdateService.NotifyCaseAttachmentAddedAsync(
                    @case.Id, attachment.Id, attachment.FilePath, attachment.FileName, attachment.FileType, attachment.UploadDate);
            }

            return Result<bool>.Success(true, "Attachments added successfully.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($">>> SAVE ERROR: {ex.Message}");
            throw;
        }
    }

    // حدود الرفع: نفس حدود التخزين (LocalFileService) بس بتتفحص بدري،
    // قبل ما أي ملف يتكتب، والرسالة بترجع للعميل بالعربي.
    private const int MaxFilesPerRequest = 10;
    private const long MaxFileSizeBytes = 5 * 1024 * 1024;
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".pdf" };

    private static bool TryValidate(List<FileModel> files, out string? error)
    {
        error = null;

        if (files.Count == 0)
        {
            error = "مفيش ملفات في الطلب.";
            return false;
        }

        if (files.Count > MaxFilesPerRequest)
        {
            error = $"أقصى عدد ملفات في المرة الواحدة {MaxFilesPerRequest}.";
            return false;
        }

        foreach (var file in files)
        {
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(extension))
            {
                error = $"نوع الملف مش مسموح ({extension}). المسموح: jpg و jpeg و png و pdf.";
                return false;
            }

            // امتداد pdf لازم يتبعت كـ application/pdf، والصور لازم تكون image/*
            var contentType = (file.ContentType ?? string.Empty).ToLowerInvariant();
            var contentTypeAllowed = extension == ".pdf"
                ? contentType == "application/pdf"
                : contentType.StartsWith("image/", StringComparison.Ordinal);
            if (!contentTypeAllowed)
            {
                error = "نوع المحتوى مش مطابق لنوع الملف.";
                return false;
            }

            if (file.Stream.CanSeek && file.Stream.Length > MaxFileSizeBytes)
            {
                error = "حجم الملف أكبر من 5 ميجا.";
                return false;
            }
        }

        return true;
    }
}
