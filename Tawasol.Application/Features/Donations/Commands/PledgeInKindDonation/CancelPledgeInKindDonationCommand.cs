using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;

public record CancelPledgeInKindDonationCommand(
    Guid PledgeId,
    Guid CaseId,
    Guid CaseItemId,
    int Quantity,
    Guid DonorId // بيتحدد من التوكن، مش من البودي
) : IRequest<Result<Guid>>
{
}