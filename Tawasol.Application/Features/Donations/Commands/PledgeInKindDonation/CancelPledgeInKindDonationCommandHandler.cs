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
    ICaseItemRepository caseItemRepository,
    IInKindDonationRepository inKindDonationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<CancelPledgeInKindDonationCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CancelPledgeInKindDonationCommand request, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null) return Result<Guid>.Failure("Case not found.");

        // قفل البند ثم التعهد جوه ترانزاكشن: إلغاءان متزامنان أو إلغاء مع
        // قبول/تسليم ما يرجّعوش الكمية مرتين ولا يكتبوا فوق حالة أحدث.
        await unitOfWork.BeginTransactionAsync(ct);

        Tawasol.Domain.Entities.CaseItem item;
        Tawasol.Domain.Entities.InKindDonation donation;
        try
        {
            var lockedItem = await caseItemRepository.GetByIdForUpdateAsync(request.CaseItemId, ct);
            if (lockedItem == null || lockedItem.CaseId != request.CaseId)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<Guid>.Failure("Item not found in this case.");
            }
            item = lockedItem;

            var locked = await inKindDonationRepository.GetByIdForUpdateAsync(request.PledgeId, ct);
            if (locked == null || locked.CaseItemId != request.CaseItemId)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<Guid>.Failure("Pledge not found.");
            }
            donation = locked;

            // صاحب التعهد بس هو اللي يقدر يلغيه، والفحص قبل أي تعديل على الكمية
            if (donation.DonorId != request.DonorId)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<Guid>.Failure(CaseAccess.ForbiddenError, "غير مصرح لك بإلغاء تعهد لا يخصك.");
            }

            // التعهد اللي اتسلم خلاص مش بيتلغي
            if (donation.Status == DonationStatus.Delivered)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<Guid>.Failure("التعهد ده اتسلم بالفعل، مش ممكن يتلغي.");
            }

            // التعهد الملغي/المرفوض خلاص ما يتلغيش تاني ولا يحرر كمية مرتين
            if (donation.Status is DonationStatus.Cancelled or DonationStatus.Rejected)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<Guid>.Failure("التعهد ده حالته اتغيرت بالفعل، مش ممكن يتلغي.");
            }

            // 🚀 الكمية بقت بتتحجز في البند بعد قبول الحكيم بس، فبنرجعها هنا
            // لو التعهد كان مقبول. التعهد اللي لسه مستني ماحجزش حاجة أصلاً.
            if (donation.Status == DonationStatus.Verified)
                item.RevertPledge(donation.Quantity);

            donation.Status = DonationStatus.Cancelled;

            caseItemRepository.Update(item);
            await inKindDonationRepository.Update(donation, ct);
            await unitOfWork.CommitTransactionAsync(ct);
        }
        catch (DomainException ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure(ex.Message);
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure($"Cancel pledge failed: {ex.Message}");
        }

        // إشعار إلغاء (مش تعهد جديد) بعد نجاح الحفظ
        await caseUpdateService.NotifyPledgeCancelledAsync(
            request.CaseId, request.CaseItemId, donation.Id, donation.DonorId, item.Name, donation.Quantity);

        return Result<Guid>.Success(donation.Id, "تم إلغاء التعهد بنجاح.");
    }
}
