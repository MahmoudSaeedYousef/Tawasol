using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.CloseCase;

public class CloseCaseCommandHandler(
    ICaseRepository caseRepository,
    IDonationRepository donationRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService,
    IOptions<UploadsOptions> uploadsOptions)
    : IRequestHandler<CloseCaseCommand, Result<bool>>
{
    // نفس حدود الرفع في إضافة المرفقات، ومكانها واحد
    private readonly UploadsOptions _uploads = uploadsOptions.Value;
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".pdf" };

    public async Task<Result<bool>> Handle(CloseCaseCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("Case not found.");

        // مفيش إقفال يدوي وفي تعهدات لسه مستنية تأكيد: المبلغ المتعهد بيه هيتعلق
        // في الهوا، والحالة المقفولة مابتقبلش تأكيد (AddContribution بيرفضها).
        var pendingPledges = await donationRepository.CountPendingByCaseAsync(@case.Id, ct);
        if (pendingPledges > 0)
            return Result<bool>.Failure(
                $"فيه {pendingPledges} تعهد لسه مستني تأكيد التحويل. أكدهم أو ارفضهم قبل إقفال الحالة.");

        var photos = request.Photos ?? [];

        // التحقق قبل أي كتابة على الديسك: العدد والحجم والنوع
        if (!TryValidate(photos, out var validationError))
            return Result<bool>.Failure(validationError!);

        var previousStatus = @case.Status.ToString();

        try
        {
            // الملاحظة بتتحفظ على الحالة مع الإقفال نفسه
            @case.CloseCase(request.ClosedBy, request.CompletionNote);
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        // الصور بتتحفظ كمرفقات للحالة بنفس مسار تخزين المرفقات الموجود
        var addedPaths = new List<string>();

        foreach (var photo in photos)
        {
            var filePath = await fileService.SaveFileAsync(photo.Stream, photo.FileName, "cases", ct);
            @case.AddAttachment(photo.FileName, filePath, photo.ContentType);
            addedPaths.Add(filePath);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // المرفقات الجديدة بتتبعت زي أي مرفق اتضاف، بعد الحفظ فقط
        foreach (var attachment in @case.Attachments.Where(a => addedPaths.Contains(a.FilePath)))
        {
            await caseUpdateService.NotifyCaseAttachmentAddedAsync(
                @case.Id, attachment.Id, attachment.FilePath, attachment.FileName, attachment.FileType, attachment.UploadDate);
        }

        await caseUpdateService.NotifyCaseStatusChangedAsync(
            @case.Id, previousStatus, @case.Status.ToString(), request.ClosedBy, title: @case.Title);

        // عدد الحالات المغلقة اتغير، فالإحصائيات بتتحدث كمان
        await caseUpdateService.NotifyVillageStatsUpdatedAsync();

        return Result<bool>.Success(true, "Case closed successfully.");
    }

    private bool TryValidate(List<FileModel> files, out string? error)
    {
        error = null;

        if (files.Count == 0) return true;

        if (files.Count > _uploads.MaxFilesPerRequest)
        {
            error = $"أقصى عدد ملفات في المرة الواحدة {_uploads.MaxFilesPerRequest}.";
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

            var contentType = (file.ContentType ?? string.Empty).ToLowerInvariant();
            var contentTypeAllowed = extension == ".pdf"
                ? contentType == "application/pdf"
                : contentType.StartsWith("image/", StringComparison.Ordinal);

            if (!contentTypeAllowed)
            {
                error = "نوع المحتوى مش مطابق لنوع الملف.";
                return false;
            }

            var limit = _uploads.MaxBytesFor(extension);
            if (file.Stream.CanSeek && file.Stream.Length > limit)
            {
                error = UploadsOptions.TooLargeMessage(extension, limit);
                return false;
            }
        }

        return true;
    }
}
