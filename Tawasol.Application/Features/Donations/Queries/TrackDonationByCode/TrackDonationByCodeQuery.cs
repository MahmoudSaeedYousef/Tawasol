using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.TrackDonationByCode;

// البحث بكود التبرع المرجعي: الضيف بياخده بعد التبرع، وبيرجع بيه للمنصة
// يشوف تبرعه وصل لفين. الكود نفسه هو المفتاح، فمفيش توكن ولا حساب.
public record TrackDonationByCodeQuery(string? Code) : IRequest<Result<DonationTrackingDto>>;
