using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queries.GetMyPledges;

public record GetMyPledgesQuery(Guid UserId) : IRequest<Result<List<MyPledgeDto>>>;