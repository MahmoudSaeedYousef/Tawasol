using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.ExtendDonationDeadline;

// تمديد الحكيم ثابت +72 ساعة من لحظة التمديد (قرار 7): مفيش
// باراميتر ساعات حر. Hours باقي في العقد للتوافق وبيتتجاهل.
public record ExtendDonationDeadlineCommand(Guid DonationId, int Hours = 72) : IRequest<Result<DateTime>>;
