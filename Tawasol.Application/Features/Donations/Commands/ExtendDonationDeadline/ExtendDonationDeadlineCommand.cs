using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.ExtendDonationDeadline;

// تمديد مهلة تأكيد التعهد: مرة واحدة بس، والمدة الافتراضية ٧٢ ساعة
public record ExtendDonationDeadlineCommand(Guid DonationId, int Hours = 72) : IRequest<Result<DateTime>>;
