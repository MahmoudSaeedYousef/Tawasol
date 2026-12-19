using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Donations.Commands.RejectDonation;

// Reason إلزامي: سبب الرفض النهائي المكتوب من الحكيم، وبيوصل للمتبرع
public record RejectDonationCommand(Guid DonationId, string? Reason = null) : IRequest<Result<bool>>;
