using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.AcceptPledge;

// قبول تعهد عيني: بيحوّل التعهد من Pending لـ Verified، وبيحجز الكمية في البند هنا بس
public record AcceptPledgeCommand(Guid PledgeId) : IRequest<Result<bool>>;
