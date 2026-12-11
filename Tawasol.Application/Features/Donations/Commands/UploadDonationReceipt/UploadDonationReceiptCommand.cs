using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

namespace Tawasol.Application.Features.Donations.Commands.UploadDonationReceipt;

// المتبرع بيرفع إيصال التبرع أو يستبدله قبل المراجعة.
// DonorId بييجي من التوكن، ومش من جسم الطلب.
public record UploadDonationReceiptCommand(Guid DonationId, Guid DonorId, FileModel File)
    : IRequest<Result<string>>;
