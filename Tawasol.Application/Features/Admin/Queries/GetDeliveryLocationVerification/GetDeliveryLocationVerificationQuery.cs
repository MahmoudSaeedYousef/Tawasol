using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Admin.Queries.GetDeliveryLocationVerification;

public record GetDeliveryLocationVerificationQuery : IRequest<Result<bool>>;
