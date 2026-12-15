using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Donations.Commands.Donate;

// الغرض افتراضياً صدقة، وهو اللي بيحدد الخزنة (مش العميل).
// Receipt هو إيصال التحويل اللي بيتحفظ مع التعهد (اختياري حسب الإعداد).
public record DonateCommand(
    Guid DonorId,
    decimal Amount,
    Guid? CaseId,
    FileModel? ProofImage,
    bool IsAnonymous = false,
    DonationPurpose Purpose = DonationPurpose.Sadaqa,
    FileModel? Receipt = null,
    string? IdempotencyKey = null,
    // قناة الدفع المختارة قبل التحويل: اختيارية للتوافق الخلفي، ولو اتبعتت
    // لازم تكون موجودة ومفعّلة وبتتسجل على التبرع للحكيم.
    Guid? TransferMethodId = null,
    // مكان الطابور لو شغال، وAlreadyPaid اختيار «أتممت الدفع بالفعل»
    Guid? QueueEntryId = null,
    bool AlreadyPaid = false) : IRequest<Result<Guid>>;
