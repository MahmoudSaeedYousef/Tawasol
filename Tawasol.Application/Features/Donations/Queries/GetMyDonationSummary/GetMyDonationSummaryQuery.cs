using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetMyDonationSummary;

// ملخص تبرعات المتبرع نفسه بالغرض (المتبرع بيتحدد من التوكن)
public record GetMyDonationSummaryQuery(Guid DonorId) : IRequest<Result<MyDonationSummaryDto>>;
