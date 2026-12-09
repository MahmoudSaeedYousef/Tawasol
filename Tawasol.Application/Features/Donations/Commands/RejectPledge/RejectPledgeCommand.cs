using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.RejectPledge;

// رفض تعهد عيني: التعهد المعلّق ماحجزش كمية في البند، فمفيش كمية ترجع
public record RejectPledgeCommand(Guid PledgeId) : IRequest<Result<bool>>;
