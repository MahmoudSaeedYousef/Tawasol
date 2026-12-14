using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Queries.TrackDonationByCode;

public class TrackDonationByCodeQueryHandler(IDonationRepository donationRepository)
    : IRequestHandler<TrackDonationByCodeQuery, Result<DonationTrackingDto>>
{
    // أكواد ثابتة، عشان الـendpoint يرد 400 و404 برسايل واضحة
    public const string CodeInvalid = "REFERENCE_CODE_INVALID";
    public const string CodeNotFound = "REFERENCE_CODE_NOT_FOUND";

    public async Task<Result<DonationTrackingDto>> Handle(
        TrackDonationByCodeQuery request, CancellationToken ct)
    {
        // نفس تحقق الأبجدية اللي التوليد بيستخدمه: ٦ لـ ٨ من غير 0 و1 وO وI.
        // الكود الغلط في الشكل بيرجع 400، والكود الصحيح اللي مش موجود 404 —
        // الاتنين من غير أي تفصيل عن الأبجدية نفسها.
        if (!GuestReferenceCode.IsValid(request.Code))
            return Result<DonationTrackingDto>.Failure(
                CodeInvalid, "الكود لازم يكون من ٦ لـ ٨ حروف أو أرقام، من غير 0 و1 وO وI.");

        var code = GuestReferenceCode.Normalize(request.Code!);

        var row = await donationRepository.GetByReferenceCodeAsync(code, ct);

        if (row is null)
            return Result<DonationTrackingDto>.Failure(
                CodeNotFound, "مفيش تبرع بالكود ده. راجع الكود وجرب تاني.");

        var donation = row.Donation;
        var nowUtc = DateTime.UtcNow;

        // مهلة التأكيد موجودة في التحويلات اللي بتحتاج مراجعة بس
        var hoursLeft = donation.ConfirmDeadline.HasValue
            ? donation.HoursLeftToConfirm(nowUtc)
            : (int?)null;

        var dto = new DonationTrackingDto(
            donation.ReferenceCode ?? code,
            donation.Status.ToString(),
            donation.Type.ToString(),
            donation.Amount ?? 0,
            donation.DonationPurpose.ToString(),
            donation.CaseId,
            row.CaseTitle,
            donation.CaseItemId,
            donation.CreatedAt,
            !string.IsNullOrWhiteSpace(donation.ReceiptUrl),
            donation.RejectionReason,
            donation.ConfirmDeadline,
            hoursLeft,
            donation.CanChangeReceipt);

        return Result<DonationTrackingDto>.Success(dto);
    }
}
