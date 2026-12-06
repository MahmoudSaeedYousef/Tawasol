using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.ConfirmDonateToFund;

public class ConfirmDonateCommandHandler(
    IUnitOfWork unitOfWork,
    ICaseRepository caseRepository)
    : IRequestHandler<ConfirmDonateToFundCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ConfirmDonateToFundCommand request, CancellationToken cancellationToken)
    {
        var hasCaseId= Guid.TryParse(request.CaseId.ToString(), out var caseId);
        if (!hasCaseId) return Result<Guid>.Success(Guid.NewGuid(), "تمت العملية بنجاح");
        
        var caseData = await caseRepository.GetByIdAsync(caseId, cancellationToken);

        var donationRecord = caseData?.Donations.FirstOrDefault(c => c.DonorId == request.DonorId);
        donationRecord?.Status = DonationStatus.Delivered;
        caseData?.CollectedAmount += request.Amount;
        if(caseData!=null) caseRepository.Update(caseData);
        
            
        await unitOfWork.SaveChangesAsync(cancellationToken);
        
        return Result<Guid>.Success(donationRecord.Id, "Donation submitted for verification.");

    }
}