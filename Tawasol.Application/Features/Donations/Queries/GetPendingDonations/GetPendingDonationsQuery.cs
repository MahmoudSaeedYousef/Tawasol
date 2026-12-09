using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetPendingDonations;

// قائمة التبرعات المالية المستنية قرار الحكيم (قبول أو رفض)
public record GetPendingDonationsQuery() : IRequest<Result<List<PendingDonationDto>>>;
