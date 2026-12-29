using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.SubmitPledgeProof;

public class SubmitPledgeProofCommandHandler(
    IFileService fileService,
    IInKindDonationRepository inKindDonationRepository,
    IUnitOfWork unitOfWork,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    ICaseUpdateService? caseUpdateService = null,
    ICaseItemRepository? caseItemRepository = null)
    : IRequestHandler<SubmitPledgeProofCommand, Result<string>>
{
    public async Task<Result<string>> Handle(SubmitPledgeProofCommand request, CancellationToken ct)
    {
        var pledge = await inKindDonationRepository.GetByIdAsync(request.PledgeId, ct);
        if (pledge == null) return Result<string>.Failure("التعهد مش موجود.");

        // الفحص قبل حفظ الملف: لو الطلب مرفوض مايفضلش ملف يتيم على السيرفر
        try
        {
            pledge.EnsureCanSubmitProof(request.DonorId);
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(ex.Message);
        }

        string proofUrl;
        try
        {
            proofUrl = await fileService.SaveFileAsync(
                request.Photo.Stream, request.Photo.FileName, "pledge-proofs", ct);
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(UploadErrors.ToArabic(ex));
        }

        try
        {
            pledge.SubmitProof(request.DonorId, proofUrl, DateTime.UtcNow);
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(ex.Message);
        }

        await inKindDonationRepository.Update(pledge, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // إشارة لحظية للحكيم وصاحب التعهد ومتابع الكود، زي إيصال
        // التبرع المالي بالظبط
        if (caseUpdateService is not null)
        {
            var owningCase = caseItemRepository is null
                ? null
                : await caseItemRepository.GetCaseByItemIdAsync(pledge.CaseItemId, ct);
            await caseUpdateService.NotifyPledgeProofSubmittedAsync(
                pledge.Id, pledge.CaseItemId, pledge.DonorId, pledge.Status.ToString(),
                owningCase?.Id);
        }

        // إثبات التسليم مستني تأكيد الحكيم: يدخل الطابور المجمّع فورًا
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<string>.Success(proofUrl, "تم رفع صورة الإثبات.");
    }
}
