using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetGuestDonations;

public class GetGuestDonationsQueryHandler(IDonationRepository donationRepository)
    : IRequestHandler<GetGuestDonationsQuery, Result<GuestDonationHistoryDto>>
{
    // كود خطأ ثابت، عشان الـendpoint يرد 400 برسالة واضحة
    public const string DeviceRequired = "DEVICE_ID_REQUIRED";

    // حد أقصى معقول: صفحة «أثري» مش سجل كامل
    public const int MaxItems = 50;

    public async Task<Result<GuestDonationHistoryDto>> Handle(GetGuestDonationsQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceHash) && string.IsNullOrWhiteSpace(request.Fingerprint))
            return Result<GuestDonationHistoryDto>.Failure(DeviceRequired,
                "لازم الهيدر X-Device-Id عشان نعرض تبرعات الجهاز ده.");

        var take = request.Take <= 0 ? MaxItems : Math.Min(request.Take, MaxItems);

        var rows = await donationRepository.GetGuestHistoryAsync(
            request.DeviceHash, request.Fingerprint, take, ct);

        // الأحدث الأول (الريبو بيرجعها مرتبة، والترتيب هنا ضمان إضافي)
        var items = rows
            .OrderByDescending(r => r.Donation.CreatedAt)
            .Select(r => new GuestDonationHistoryItemDto(
                r.Donation.Id,
                r.Donation.ReferenceCode,
                r.Donation.Amount ?? 0,
                r.Donation.CreatedAt,
                r.Donation.Status.ToString(),
                r.Donation.CaseId,
                r.CaseTitle,
                r.Donation.RejectionReason,
                r.Donation.DonationPurpose.ToString()))
            .ToList();

        // المؤكد بس هو اللي دخل فعلًا؛ المعلّق بيتعرض لوحده
        var total = items
            .Where(i => i.Status == nameof(DonationStatus.Verified) || i.Status == nameof(DonationStatus.Delivered))
            .Sum(i => i.Amount);

        var pending = items
            .Where(i => i.Status == nameof(DonationStatus.Pending))
            .Sum(i => i.Amount);

        var summary = new GuestDonationHistoryDto(
            total,
            pending,
            items.Count,
            items.Count(i => i.Status == nameof(DonationStatus.Pending)),
            items.Count(i => i.Status == nameof(DonationStatus.Verified) || i.Status == nameof(DonationStatus.Delivered)),
            items.Count(i => i.Status == nameof(DonationStatus.Rejected)),
            items);

        return Result<GuestDonationHistoryDto>.Success(summary);
    }
}
