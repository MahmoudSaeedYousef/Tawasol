using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Donations.Commands.DonateToFund;

// الخزنة مابقتش من العميل: بتتحسب من الغرض في الدومين (WalletRouting).
// Receipt هو إيصال التحويل اللي بيتحفظ مع التعهد (اختياري حسب الإعداد).
public record DonateToFundCommand(
    Guid DonorId,
    Guid? CaseId,
    decimal Amount,
    FileModel? ProofImage,
    bool IsAnonymous = false,
    DonationPurpose Purpose = DonationPurpose.Sadaqa,
    FileModel? Receipt = null,
    string? IdempotencyKey = null,
    // قناة الدفع المختارة قبل التحويل: إجبارية، ولازم تكون موجودة ومفعّلة،
    // ولقطتها الكاملة بتتسجل على التبرع للحكيم.
    Guid? TransferMethodId = null,
    // مكان الطابور لو شغال، وAlreadyPaid اختيار «أتممت الدفع بالفعل»
    Guid? QueueEntryId = null,
    bool AlreadyPaid = false) : IRequest<Result<Guid>>;
