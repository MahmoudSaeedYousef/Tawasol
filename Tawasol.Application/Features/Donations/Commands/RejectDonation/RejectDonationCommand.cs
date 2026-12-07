using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.RejectDonation;

public record RejectDonationCommand(Guid DonationId) : IRequest<Result<bool>>;
