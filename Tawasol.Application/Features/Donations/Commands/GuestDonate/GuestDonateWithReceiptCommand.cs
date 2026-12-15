using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Donations.Commands.GuestDonate;

// نفس تبرع الضيف، بس ومعاه إيصال التحويل (إنستاباي / فودافون كاش / حوالة).
// منفصل عن GuestDonateCommand عشان الطلب من غير إيصال يفضل زي ما هو،
// والاتنين بيوصلوا لنفس المنطق في الـhandler.
public record GuestDonateWithReceiptCommand(
    Guid CaseId,
    decimal Amount,
    string? Fingerprint,
    FileModel Receipt,
    string? IdempotencyKey = null,
    DonationPurpose Purpose = DonationPurpose.Sadaqa,
    Guid? TransferMethodId = null,
    Guid? QueueEntryId = null,
    bool AlreadyPaid = false,
    string? GuestDeviceHash = null)
    : IRequest<Result<GuestDonationResponseDto>>;
