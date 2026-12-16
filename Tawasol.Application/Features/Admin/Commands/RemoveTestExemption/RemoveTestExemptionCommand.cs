using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Admin.Commands.RemoveTestExemption;

// شيل استثناء تجربة من القائمة (الحكيم بس): من لحظة الشيل
// الجهاز/الحساب بيرجع لحدود المحاولات العادية.
public record RemoveTestExemptionCommand(Guid Id, Guid ActorId, bool IsHakim)
    : IRequest<Result<bool>>;
