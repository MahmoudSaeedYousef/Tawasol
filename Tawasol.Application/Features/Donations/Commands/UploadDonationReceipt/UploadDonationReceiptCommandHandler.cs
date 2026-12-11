using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.UploadDonationReceipt;

public class UploadDonationReceiptCommandHandler(
    IDonationRepository donationRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork)
    : IRequestHandler<UploadDonationReceiptCommand, Result<string>>
{
    public async Task<Result<string>> Handle(UploadDonationReceiptCommand request, CancellationToken ct)
    {
        var donation = await donationRepository.GetByIdAsync(request.DonationId, ct);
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
        try
        {
            // نفس خدمة الملفات: الامتدادات المسموحة والحدود والبصمة كلها فيها
            receiptUrl = await fileService.SaveFileAsync(
                request.File.Stream, request.File.FileName, "receipts", ct);
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(UploadErrors.ToArabic(ex));
        }

        try
        {
            donation.SetReceipt(request.DonorId, receiptUrl, request.File.ContentType, DateTime.UtcNow);
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(UploadErrors.ToArabic(ex));
        }

        await unitOfWork.SaveChangesAsync(ct);

        return Result<string>.Success(receiptUrl, "تم رفع الإيصال.");
    }
}
