using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetPendingPledges;

// قائمة التعهدات العينية المستنية قرار الحكيم (قبول أو رفض)
public record GetPendingPledgesQuery() : IRequest<Result<List<PendingPledgeDto>>>;
