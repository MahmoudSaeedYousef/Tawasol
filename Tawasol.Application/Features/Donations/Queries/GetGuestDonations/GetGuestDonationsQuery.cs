using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetGuestDonations;

// تبرعات الزائر على الجهاز ده: بصمة الجهاز (الأساس)، وبصمة العنوان+الجهاز
// كاحتياطي للتبرعات القديمة اللي اتسجلت قبل ما نخزن بصمة الجهاز.
public record GetGuestDonationsQuery(string? DeviceHash, string? Fingerprint, int Take = 50)
    : IRequest<Result<GuestDonationHistoryDto>>;
