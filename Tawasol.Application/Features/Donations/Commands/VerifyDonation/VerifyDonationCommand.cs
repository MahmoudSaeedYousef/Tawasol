using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.VerifyDonation;

public record VerifyDonationCommand(Guid DonationId) : IRequest<Result<bool>>;
