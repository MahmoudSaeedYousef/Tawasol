using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.UploadDonationReceipt;

public class UploadDonationReceiptCommandHandler(
    IDonationRepository donationRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<UploadDonationReceiptCommand, Result<string>>
{
    public async Task<Result<string>> Handle(UploadDonationReceiptCommand request, CancellationToken ct)
    {
        var donation = await donationRepository.GetByIdAsync(request.DonationId, ct);
        var wasSuspended = donation?.IsSuspended == true;
        if (donation == null) return Result<string>.Failure("التبرع مش موجود.");

        // الفحص قبل حفظ الملف: لو الطلب مرفوض مايفضلش ملف يتيم على السيرفر
        try
        {
            donation.EnsureCanSetReceipt(request.DonorId);
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(UploadErrors.ToArabic(ex));
        }

        string receiptUrl;
        SavedFile saved;
        try
        {
            // البصمة هي الحكم: النوع والامتداد من محتوى الملف، مش من اسمه ولا من
            // الـContent-Type اللي الموبايل بيبعته (بيبقى application/octet-stream
            // والصورة مضغوطة JPEG باسم .png).
            saved = await fileService.SaveSniffedFileAsync(
                request.File.Stream, request.File.FileName, "receipts", ct);
            receiptUrl = saved.Path;
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(UploadErrors.ToArabic(ex));
        }

        try
        {
            donation.SetReceipt(request.DonorId, saved.Path, saved.ContentType, DateTime.UtcNow);
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(UploadErrors.ToArabic(ex));
        }

        await unitOfWork.SaveChangesAsync(ct);

        // إشارة لحظية للحكيم وصاحب الطلب ومتابع الكود: من غيرها
        // الحكيم لازم يعمل refresh عشان يشوف الإيصال الجديد.
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyDonationReceiptUploadedAsync(
                donation.CaseId, donation.Id, donation.DonorId, wasSuspended);

        // الإيصال وصل: التبرع بقى جاهز لمراجعة الحكيم في الطابور المجمّع
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<string>.Success(receiptUrl, wasSuspended
            ? "اترفع المرفق الجديد ورجع طلب الدفع للحكيم يراجعه."
            : "تم رفع الإيصال.");
    }
}
