using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetDonationReferenceCode;

// كود تبرع واحد لصاحبه: بيتنادى بعد التبرع المسجل مباشرة عشان التطبيق يعرض
// الكود زي ما بيعمل مع تبرع الضيف.
public record GetDonationReferenceCodeQuery(Guid DonationId, Guid UserId)
    : IRequest<Result<DonationCodeDto>>;
