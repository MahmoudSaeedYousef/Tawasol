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
    // قناة الدفع المختارة قبل التحويل: اختيارية للتوافق الخلفي، ولو اتبعتت
    // لازم تكون موجودة ومفعّلة وبتتسجل على التبرع للحكيم.
    Guid? TransferMethodId = null,
    // حجز مبلغ سابق اختياري لما التبرع على حالة
    Guid? HoldId = null) : IRequest<Result<Guid>>;
