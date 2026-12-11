using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Donations.Commands.DonateToFund;

// الخزنة مابقتش من العميل: بتتحسب من الغرض في الدومين (WalletRouting)
public record DonateToFundCommand(
    Guid DonorId,
    Guid? CaseId,
    decimal Amount,
    FileModel? ProofImage,
    bool IsAnonymous = false,
    DonationPurpose Purpose = DonationPurpose.Sadaqa) : IRequest<Result<Guid>>;
