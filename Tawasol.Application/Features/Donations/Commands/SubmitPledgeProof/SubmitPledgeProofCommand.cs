using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

namespace Tawasol.Application.Features.Donations.Commands.SubmitPledgeProof;

// المتعهد بيرفع صورة إثبات التعهد بعد ما الحكيم يقبله.
// DonorId بييجي من التوكن، ومش من جسم الطلب.
public record SubmitPledgeProofCommand(Guid PledgeId, Guid DonorId, FileModel Photo)
    : IRequest<Result<string>>;
