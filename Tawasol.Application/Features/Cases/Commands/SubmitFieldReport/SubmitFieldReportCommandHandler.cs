using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Cases.Commands.SubmitFieldReport;

public class SubmitFieldReportCommandHandler(
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService,
    IOptions<UploadsOptions> uploadsOptions,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<SubmitFieldReportCommand, Result<bool>>
{
    // حد الصور من إعدادات Uploads، عشان الفحص يحصل قبل أي كتابة على الديسك
    private readonly UploadsOptions _uploads = uploadsOptions.Value;

    public async Task<Result<bool>> Handle(SubmitFieldReportCommand request, CancellationToken ct)
    {
        try
        {
            var @case = await caseRepository.GetByIdWithReportsAsync(request.CaseId, ct);
            if (@case == null)
                return Result<bool>.Failure("Case not found.");

            // التقرير الميداني على الحالات اللي في نطاق الباحث بس
            if (!CaseAccess.CanView(@case, request.ResearcherId, CaseAccess.ResearcherRole))
                return Result<bool>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بتقديم تقرير على هذه الحالة.");

            var report = new VerificationReport(request.CaseId, request.ResearcherId, request.FieldNotes, request.IsUrgent);
        
            if (request.Photos is { Count: > 0 })
            {
                if (request.Photos.Count > 3)
                    return Result<bool>.Failure("الحد الأقصى للصور هو 3 صور فقط.");

                foreach (var photo in request.Photos)
                {
                    // نفس حد الصور في إعدادات Uploads، بس قبل الحفظ مش بعده
                    var photoExtension = Path.GetExtension(photo.FileName).ToLowerInvariant();
                    var photoLimit = _uploads.MaxBytesFor(photoExtension);
                    if (photo.Length > photoLimit)
                        return Result<bool>.Failure(UploadsOptions.TooLargeMessage(photoExtension, photoLimit));

                    var filePath = await fileService.SaveFileAsync(photo, "research-reports"); 
                    // var filePath = await fileService.SaveFileAsync(photo, "research-reports"); 
                    report.AddAttachment(filePath); 
                }
            }

            // ⚡ الاستدعاء الموحد والنظيف: إضافة التقرير وتحديث الحالة جوه خطوة واحدة
            var previousStatus = @case.Status.ToString();
            @case.SubmitResearch(report);
            // @case.SubmitResearch(report);
            //
            // // 🔥 الحل القاتل للـ Concurrency: إجبار الـ EF على معاملة التقرير ومرفقاته كـ INSERT جديد
            // var dbContext = (AppDbContext)unitOfWork.c; // أو الطريقة اللي بتجيب بيها الـ DbContext الحقيقي عندك
            // dbContext.Entry(report).State = EntityState.Added;
            //
            // foreach (var attachment in report.Attachments)
            // {
            //     dbContext.Entry(attachment).State = EntityState.Added;
            // }
            await unitOfWork.SaveChangesAsync(ct);

            await caseUpdateService.NotifyCaseReportSubmittedAsync(
                @case.Id, report.Id, report.IsUrgent, report.Attachments.Count, report.CreatedAt);
            await caseUpdateService.NotifyCaseStatusChangedAsync(
                @case.Id, previousStatus, @case.Status.ToString(), request.ResearcherId, title: @case.Title, ownerId: @case.CreatedBy);

            // التقرير الميداني وصل: الحالة دخلت طابور قرار الحكيم مجمّعة
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            return Result<bool>.Success(true, "Field report submitted successfully.");
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }
    }
}
