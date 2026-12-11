using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.Donate;

public class DonateCommandHandler(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    IFileService fileService,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<DonateCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(DonateCommand request, CancellationToken ct)
    {
        // التبرع المالي على حالة منشورة بس، والفحص قبل حفظ أي ملف
        if (request.CaseId.HasValue)
        {
            var @case = await caseRepository.GetByIdAsync(request.CaseId.Value, ct);
            if (@case == null) return Result<Guid>.Failure("Case not found.");
            if (@case.Status != CaseStatus.Published)
                return Result<Guid>.Failure("لا يمكن التبرع إلا على حالة منشورة.");

            // طلب معلق واحد بس لكل حالة: الفحص هنا في الباك اند مش في الموبايل بس
            if (await donationRepository.HasPendingDonationOnCaseAsync(request.DonorId, request.CaseId.Value, ct))
                return Result<Guid>.Failure(
                    "عندك تبرع على الحالة دي لسه تحت المراجعة. استنى لحد ما يتم تأكيده أو رفضه قبل ما تبعت تبرع جديد.");
        }

        // الصورة اختيارية: بنحفظ بس لو اتبعتت
        var proofUrl = request.ProofImage == null
            ? null
            : await fileService.SaveFileAsync(request.ProofImage.Stream, request.ProofImage.FileName, "donations", ct);
        
        // الغرض بيتحفظ على التبرع، والخزنة بتتحسب منه وقت الاعتماد
        var donation = new Donation(request.DonorId, request.Amount, proofUrl, request.CaseId,
            isAnonymous: request.IsAnonymous, purpose: request.Purpose);
        
        await donationRepository.AddAsync(donation, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // الحكيم يعرف إن فيه تبرع مستني مراجعة، والتبرع نفسه لسه Pending
        await caseUpdateService.NotifyDonationPendingCreatedAsync(
            donation.Id, donation.Amount ?? 0, donation.CaseId, donation.DonorId);

        return Result<Guid>.Success(donation.Id, "Donation submitted for verification.");
    }
}
