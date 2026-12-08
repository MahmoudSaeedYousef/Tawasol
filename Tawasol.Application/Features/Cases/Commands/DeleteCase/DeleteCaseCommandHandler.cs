using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.DeleteCase;

// حذف نهائي: الحالة وتبرعاتها المالية وتعهداتها العينية وبنودها وتقاريرها،
// وبعد نجاح الحفظ بيتشال ملفاتها من التخزين.
public class DeleteCaseCommandHandler(
    ICaseRepository caseRepository,
    IDonationRepository donationRepository,
    IInKindDonationRepository inKindDonationRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork,
    ILogger<DeleteCaseCommandHandler> logger)
    : IRequestHandler<DeleteCaseCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(DeleteCaseCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<bool>.Failure("الحالة غير موجودة.");

        // الحذف النهائي للحالات المكتملة بس
        if (@case.Status != CaseStatus.Closed && @case.Status != CaseStatus.Fulfilled)
            return Result<bool>.Failure("لا يمكن حذف الحالة إلا بعد إغلاقها أو اكتمالها.");

        // كل مسارات الملفات المرتبطة، بتتجمع قبل أي حذف عشان تتشال من التخزين بعد نجاح الحفظ
        var filePaths = new List<string>();
        filePaths.AddRange(@case.Attachments.Select(a => a.FilePath));
        filePaths.AddRange(@case.VerificationReports.SelectMany(r => r.Attachments).Select(a => a.FilePath));
        filePaths.AddRange(@case.Donations
            .Where(d => !string.IsNullOrWhiteSpace(d.ProofPictureUrl))
            .Select(d => d.ProofPictureUrl!));

        // التعهدات العينية مربوطة ببنود الحالة من غير FK، فبتتجاب بالبنود وبتتشال مع الحالة
        var itemIds = @case.Items.Select(i => i.Id).ToList();
        var inKindDonations = itemIds.Count == 0
            ? new List<InKindDonation>()
            : (await inKindDonationRepository.GetAllAsync(d => itemIds.Contains(d.CaseItemId), ct)).ToList();

        foreach (var inKind in inKindDonations)
        {
            if (!string.IsNullOrWhiteSpace(inKind.EvidencePhotoUrl))
                filePaths.Add(inKind.EvidencePhotoUrl!);
            if (!string.IsNullOrWhiteSpace(inKind.DeliveryPhotoUrl))
                filePaths.Add(inKind.DeliveryPhotoUrl!);
        }

        // التبرعات المالية FK بـNO ACTION، فلازم تتشال قبل الحالة
        foreach (var donation in @case.Donations.ToList())
            donationRepository.Delete(donation);

        if (inKindDonations.Count != 0)
            inKindDonationRepository.DeleteRange(inKindDonations);

        // الكاسكيد بيشيل البنود والمرفقات والتقارير
        caseRepository.Delete(@case);
        await unitOfWork.SaveChangesAsync(ct);

        // بعد نجاح الحفظ فقط: مسح الملفات من التخزين. فشل ملف واحد مايوقفش الباقي.
        foreach (var path in filePaths.Distinct())
        {
            try
            {
                fileService.DeleteFile(path);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "تعذر حذف الملف {Path} بعد حذف الحالة {CaseId}", path, @case.Id);
            }
        }

        return Result<bool>.Success(true, "تم حذف الحالة وكل ما يتعلق بها نهائياً.");
    }
}
