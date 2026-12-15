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
    string? IdempotencyKey = null) : IRequest<Result<Guid>>;
