using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.RejectDonation;

public class RejectDonationCommandHandler(
    IDonationRepository donationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<RejectDonationCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RejectDonationCommand request, CancellationToken ct)
    {
        var donation = await donationRepository.GetByIdAsync(request.DonationId, ct);
        if (donation == null) return Result<bool>.Failure("Donation not found.");

        try
        {
            // الرفض مسموح للتبرع المعلّق بس، ومش بيلمس مبلغ الحالة المجمّع
            donation.Reject();
        }
        catch (DomainException ex)
        {
            return Result<bool>.Failure(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(ct);

        await caseUpdateService.NotifyDonationRejectedAsync(donation.CaseId, donation.Id, null, donation.DonorId);

        return Result<bool>.Success(true, "Donation rejected.");
    }
}
