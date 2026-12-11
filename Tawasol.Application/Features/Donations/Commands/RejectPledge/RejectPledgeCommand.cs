using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.RejectPledge;

// رفض تعهد عيني: التعهد المعلّق ماحجزش كمية في البند، فمفيش كمية ترجع
// Reason اختياري: سبب الرفض اللي الحكيم بيبعته، وبيوصل للمتعهد في تعهداته
public record RejectPledgeCommand(Guid PledgeId, string? Reason = null) : IRequest<Result<bool>>;
