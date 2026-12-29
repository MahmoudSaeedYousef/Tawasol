using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetPendingDonations;

public class GetPendingDonationsQueryHandler(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository)
    : IRequestHandler<GetPendingDonationsQuery, Result<List<PendingDonationDto>>>
{
    public async Task<Result<List<PendingDonationDto>>> Handle(GetPendingDonationsQuery request, CancellationToken ct)
    {
        var pendingDonations = await donationRepository.GetByStatusAsync(DonationStatus.Pending, ct);
        var dtos = new List<PendingDonationDto>();

        // الأقدم الأول، عشان اللي مستني أطول وقت يتراجع الأول
        foreach (var donation in pendingDonations.OrderBy(d => d.CreatedAt))
        {
            // تبرع الضيف مالوش حساب ولا اسم، والكود المرجعي هو اللي بيطابق بيه
            var donor = donation.DonorId.HasValue
                ? await userRepository.GetByIdAsync(donation.DonorId.Value, ct)
                : null;

            string? caseTitle = null;
            if (donation.CaseId.HasValue)
            {
                var @case = await caseRepository.GetByIdAsync(donation.CaseId.Value, ct);
                caseTitle = @case?.Title;
            }

            string? surplusCaseTitle = null;
            if (donation.SurplusIntendedCaseId.HasValue)
            {
                var intended = await caseRepository.GetByIdAsync(
                    donation.SurplusIntendedCaseId.Value, ct);
                surplusCaseTitle = intended?.Title;
            }

            dtos.Add(new PendingDonationDto
            {
                Id = donation.Id,
                DonorId = donation.DonorId,
                DonorName = donation.IsGuestDonation ? "تبرع ضيف" : donor?.FullName ?? "متبرع",
                IsGuestDonation = donation.IsGuestDonation,
                ReferenceCode = donation.ReferenceCode,
                IsAnonymous = donation.IsAnonymous,
                Amount = donation.Amount ?? 0,
                Purpose = donation.DonationPurpose.ToString(),
                CaseId = donation.CaseId,
                CaseTitle = caseTitle,
                ProofPictureUrl = donation.ProofPictureUrl,
                ReceiptUrl = donation.ReceiptUrl,
                ReceiptContentType = donation.ReceiptContentType,
                CreatedAt = donation.CreatedAt,

                // المهلة محسوبة من التبرع نفسه، ومفيش استعلام زيادة
                ConfirmDeadline = donation.ConfirmDeadline,
                HoursLeftToConfirm = donation.ConfirmDeadline.HasValue
                    ? donation.HoursLeftToConfirm(DateTime.UtcNow)
                    : null,
                IsExpired = donation.IsExpired(DateTime.UtcNow),
                ExtendedAt = donation.ExtendedAt,
                TransferMethodId = donation.TransferMethodId,
                TransferMethodKind = donation.TransferMethodKind,
                IsSurplus = donation.IsSurplusAwaitingDecision,
                SurplusIntendedCaseId = donation.SurplusIntendedCaseId,
                SurplusIntendedCaseTitle = surplusCaseTitle,
                SurplusReason = donation.SurplusReason,
                PaymentCode = donation.ReferenceCode,
                SurplusResolution = donation.IsSurplus
                    ? donation.SurplusResolution.ToString() : null,
                SurplusRedirectedToCaseId = donation.SurplusRedirectedToCaseId,
                SurplusRefundRequestedAtUtc = donation.SurplusRefundRequestedAtUtc,
                SurplusResolvedAtUtc = donation.SurplusResolvedAtUtc,
                NeedsDonorChoice = donation.IsSurplusAwaitingDecision,
                ReasonCode = donation.IsSurplusAwaitingDecision
                    ? donation.SurplusReason : null,
                Outcome = DonationQueueConversion.OutcomeFor(donation),
                TransferMethodNumber = donation.TransferMethodNumber,
                TransferMethodRecipientName = donation.TransferMethodRecipientName,
                TransferMethodNoteInstruction = donation.TransferMethodNoteInstruction,
                TransferMethodPaymentLink = donation.TransferMethodPaymentLink,
                IsSuspended = donation.IsSuspended,
                SuspensionReason = donation.SuspensionReason,
                SuspendedAtUtc = donation.SuspendedAtUtc,
                CompletionDeadlineUtc = donation.CompletionDeadlineUtc,
                IsSuspensionOverdue = donation.IsSuspensionOverdue(DateTime.UtcNow),
                AttachmentsCompletedAtUtc = donation.AttachmentsCompletedAtUtc,
                NeedsHakimSettlement = donation.NeedsHakimSettlement,
                DonorDeletedAtUtc = donation.DonorDeletedAtUtc
            });
        }

        return Result<List<PendingDonationDto>>.Success(dtos);
    }
}
