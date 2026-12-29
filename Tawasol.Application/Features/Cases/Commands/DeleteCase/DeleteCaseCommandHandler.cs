using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Cases.Commands.DeleteCase;

// حذف نهائي لأي حالة (مش بس المقفولة/المكتملة) مع كل ما يتعلق بها.
// الترتيب مقصود: صفوف الداتابيز الأول في ترانزاكشن واحدة، وبعد الـ commit بس
// الملفات بتدخل طابور حذف بيتنفذ فوراً، ولو فشل بيتعاد تلقائياً من الجوب.
public class DeleteCaseCommandHandler(
    ICaseRepository caseRepository,
    IPendingFileDeletionRepository pendingFileDeletionRepository,
    IFileCleanupService fileCleanupService,
    ICaseUpdateService caseUpdateService,
    IOptions<CaseDeletionOptions> caseDeletionOptions,
    IUnitOfWork unitOfWork,
    ILogger<DeleteCaseCommandHandler> logger)
    : IRequestHandler<DeleteCaseCommand, Result<DeleteCaseResponseDto>>
{
    public async Task<Result<DeleteCaseResponseDto>> Handle(DeleteCaseCommand request, CancellationToken ct)
    {
        // حاجز أمان حقيقي: الحذف الدائم مقفول في الإنتاج افتراضياً، مش تحذير في الرد
        if (!caseDeletionOptions.Value.Enabled)
        {
            return Result<DeleteCaseResponseDto>.Failure(
                "الحذف النهائي للحالات متقفل في البيئة دي. يفتح من إعداد DangerousOperations:CaseDeletion:Enabled.");
        }

        CaseCascadeResult cascade;

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            // بيجيب مسارات الملفات ويحذف صفوف كل الجداول في نفس الترانزاكشن
            var deleted = await caseRepository.DeleteCascadeAsync(request.CaseId, ct);
            if (deleted == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<DeleteCaseResponseDto>.Failure("الحالة غير موجودة.");
            }

            cascade = deleted;

            // طابور الملفات بيتكتب مع نفس الحذف: لو الداتابيز رجعت، مفيش ملفات هتتشال،
            // ولو الداتابيز نجحت، كل ملف ليه صف يعرفنا نرجع نمسحه لو المسح فشل.
            var filePaths = cascade.FilePaths
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (filePaths.Count > 0)
            {
                await pendingFileDeletionRepository.AddRangeAsync(
                    filePaths.Select(p => new PendingFileDeletion(p, request.CaseId)), ct);
            }

            await unitOfWork.CommitTransactionAsync(ct);
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            logger.LogError(ex, "فشل حذف الحالة {CaseId}، واترجعت كل التغييرات", request.CaseId);
            return Result<DeleteCaseResponseDto>.Failure("فشل حذف الحالة، ولم يتغير أي شيء.");
        }

        var totalFiles = cascade.FilePaths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        // بعد الـ commit بس: الملفات. أي فشل هنا بيسيب الصفوف في الطابور للجوب.
        var cleanup = new FileCleanupResult(0, 0);
        try
        {
            cleanup = await fileCleanupService.ProcessPendingAsync(500, request.CaseId, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "الصفوف اتشالت لكن تعذر تشغيل حذف ملفات الحالة {CaseId} الآن، وهيتعاد من الجوب", request.CaseId);
        }

        // الشاشات المفتوحة على الحالة وقوائمها تعيد الجلب: العامة
        // بس لو كانت ظاهرة ليهم قبل الحذف
        try
        {
            await caseUpdateService.NotifyCaseChangedAsync(
                request.CaseId, "Deleted", cascade.WasPubliclyVisible);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث إشارة حذف الحالة {CaseId}", request.CaseId);
        }

        // أرقام القرية بتتغير بالحذف، فبنبلغ الشاشات المفتوحة
        try
        {
            await caseUpdateService.NotifyVillageStatsUpdatedAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر بث تحديث أرقام القرية بعد حذف الحالة {CaseId}", request.CaseId);
        }

        var response = new DeleteCaseResponseDto
        {
            CaseId = request.CaseId,
            Donations = cascade.Donations,
            InKindPledges = cascade.InKindDonations,
            Items = cascade.CaseItems,
            Attachments = cascade.CaseAttachments,
            VerificationReports = cascade.VerificationReports,
            VerificationReportAttachments = cascade.VerificationReportAttachments,
            TimelineEvents = cascade.CaseEvents,
            Notifications = cascade.Notifications,
            FilesDeleted = cleanup.Deleted,
            FilesQueuedForRetry = Math.Max(0, totalFiles - cleanup.Deleted)
        };

        return Result<DeleteCaseResponseDto>.Success(response, "تم حذف الحالة وكل ما يتعلق بها نهائياً.");
    }
}
