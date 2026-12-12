using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.RejectDonation;

// Reason اختياري: سبب الرفض اللي الحكيم بيبعته، وبيوصل للمتعهد
public record RejectDonationCommand(Guid DonationId, string? Reason = null) : IRequest<Result<bool>>;
