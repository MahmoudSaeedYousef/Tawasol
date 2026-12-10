using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;

public class CancelPledgeInKindDonationCommandHandler(
    ICaseRepository caseRepository,
    IInKindDonationRepository inKindDonationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<CancelPledgeInKindDonationCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CancelPledgeInKindDonationCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null) return Result<Guid>.Failure("Case not found.");

        var item = @case.Items.FirstOrDefault(i => i.Id == request.CaseItemId);
        if (item == null) return Result<Guid>.Failure("Item not found in this case.");

        var donations = await inKindDonationRepository.GetByCaseItemIdAsync(request.CaseItemId, ct);
        var donation = donations.FirstOrDefault(d => d.Id == request.PledgeId);
        if (donation == null) return Result<Guid>.Failure("Pledge not found.");

        // صاحب التعهد بس هو اللي يقدر يلغيه، والفحص قبل أي تعديل على الكمية
        if (donation.DonorId != request.DonorId)
            return Result<Guid>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بإلغاء تعهد لا يخصك.");

        // التعهد اللي اتسلم خلاص مش بيتلغي
        if (donation.Status == DonationStatus.Delivered)
            return Result<Guid>.Failure("التعهد ده اتسلم بالفعل، مش ممكن يتلغي.");

        // 🚀 الكمية بقت بتتحجز في البند بعد قبول الحكيم بس، فبنرجعها هنا
        // لو التعهد كان مقبول. التعهد اللي لسه مستني ماحجزش حاجة أصلاً.
        if (donation.Status == DonationStatus.Verified)
        {
            try
            {
                item.RevertPledge(donation.Quantity);
            }
            catch (DomainException ex)
            {
                return Result<Guid>.Failure(ex.Message);
            }
        }

        donation.Status = DonationStatus.Cancelled;

        await inKindDonationRepository.Update(donation, ct);
        // حفظ التغييرات في سياق واحد مجمع (AppDbContext الموحد)
        await unitOfWork.SaveChangesAsync(ct);

        // إشعار إلغاء (مش تعهد جديد) بعد نجاح الحفظ
        await caseUpdateService.NotifyPledgeCancelledAsync(
            request.CaseId, request.CaseItemId, donation.Id, donation.DonorId, item.Name, donation.Quantity);

        return Result<Guid>.Success(donation.Id, "تم إلغاء التعهد بنجاح.");
    }
}
