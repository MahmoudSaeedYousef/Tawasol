using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.RejectDonation;

public class RejectDonationCommandHandler(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<RejectDonationCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RejectDonationCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // قفل صف التبرع: تأكيد ورفض في نفس اللحظة ما يعدّوش الاتنين
            var donation = await donationRepository.GetByIdForUpdateAsync(request.DonationId, ct);
            if (donation == null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure("التبرع مش موجود.");
            }

            try
            {
                // الرفض مسموح للتبرع المعلّق بس، ومش بيلمس مبلغ الحالة المجمّع
                donation.Reject(request.Reason);
            }
            catch (DomainException ex)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<bool>.Failure(ex.Message);
            }

            // المبلغ المتعهد بيه بيرجع للمتبقي، ولو الحالة كانت معلنة اكتمال
            // بترجع تتفتح لوحدها (الإقفال محسوب من المتعهد بيه).
            // تبرع الضيف عمره ما دخل في المتعهد بيه، فمفيش حاجة تتحرر منه.
            if (donation.CaseId.HasValue && !donation.IsGuestDonation)
            {
                var @case = await caseRepository.GetByIdForUpdateAsync(donation.CaseId.Value, ct);
                @case?.ReleasePledge(donation.Amount ?? 0);
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // المبلغ بيتبعت مع الحدث عشان الشريط الطاير يكتب «تعهدك بـ500 اترفض»
            await caseUpdateService.NotifyDonationRejectedAsync(
                donation.CaseId, donation.Id, donation.RejectionReason, donation.DonorId, donation.Amount ?? 0);

            return Result<bool>.Success(true, "تم رفض التعهد، والمبلغ رجع للمتبقي.");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<bool>.Failure($"Reject donation failed: {ex.Message}");
        }
    }
}
