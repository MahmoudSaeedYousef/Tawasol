using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.ConfirmDonateToFund;

public abstract record ConfirmDonateToFundCommand(
    Guid DonorId,
    Guid? CaseId,
    decimal Amount) : IRequest<Result<Guid>>;