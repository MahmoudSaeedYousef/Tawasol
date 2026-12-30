using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;

public class PledgeInKindDonationCommandHandler(
    ICaseRepository caseRepository,
    ICaseItemRepository caseItemRepository,
    IInKindDonationRepository inKindDonationRepository,
    // فحص فرادة الكود المرجعي محتاج الجدولين، فبناخد ريبو التبرعات كمان
    IDonationRepository donationRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<PledgeInKindDonationCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(PledgeInKindDonationCommand request, CancellationToken ct)
    {
        // بوابة موافقة التسجيل: لا تعهد عيني قبل موافقة الحكيم
        var pledgeDonor = await userRepository.GetByIdAsync(request.DonorId, ct);
        if (RegistrationGate.Block(pledgeDonor) is { } registrationBlock)
            return Result<Guid>.Failure(registrationBlock.Code, registrationBlock.Message);

        var idempotencyKey = IdempotencyKey.Scope($"pledge:{request.DonorId}", request.IdempotencyKey);
        if (idempotencyKey != null
            && await inKindDonationRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct) is { } existing)
            return Result<Guid>.Success(existing.Id, "تم تسجيل التعهد، وهو مستني قبول الحكيم.");

        // قفل صف البند جوه ترانزاكشن قبل قراءة المتاح: تعهدان متزامنان على
        // نفس البند بيتنفذوا واحد ورا التاني، فالتاني بيشوف تعهد الأول
        // المعلّق في الحساب وما يتعداش الكمية المطلوبة.
        await unitOfWork.BeginTransactionAsync(ct);

        CaseItem item;
        InKindDonation donation;
        try
        {
        var lockedItem = await caseItemRepository.GetByIdForUpdateAsync(request.CaseItemId, ct);
        if (lockedItem == null || lockedItem.CaseId != request.CaseId)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure("Item not found in this case.");
        }
        item = lockedItem;

        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure("Case not found.");
        }

        // التعهد على الحالات المنشورة بس
        if (@case.Status != CaseStatus.Published)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure("لا يمكن التعهد إلا على حالة منشورة.");
        }

        if (request.Quantity <= 0)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure("يجب أن تكون كمية التعهد أكبر من الصفر.");
        }

        if (item.Status == CaseItemStatus.Delivered)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure("هذا العنصر تم تسليمه بالكامل للمستفيد بالفعل.");
        }

        // 🚀 التعهد بقى مايحجزش كمية في البند. الكمية بتتحجز في AcceptPledgeCommand
        // بعد قبول الحكيم. عشان كده المتاح للتعهد = المتبقي في البند ناقص
        // التعهدات اللي لسه مستنية القرار، وإلا ممكن نتعهد بأكتر من المطلوب.
        var pledgesOnItem = await inKindDonationRepository.GetByCaseItemIdAsync(item.Id, ct);
        var pendingQuantity = pledgesOnItem
            .Where(d => d.Status == DonationStatus.Pending)
            .Sum(d => d.Quantity);

        var availableToPledge = item.RemainingAmount - pendingQuantity;
        if (request.Quantity > availableToPledge)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure(
                $"الكمية المطلوبة ({request.Quantity}) أكبر من الكمية المتاحة للتعهد ({availableToPledge}).");
        }

        // كود مرجعي للتعهد: المتعهد بيرجع بيه للمنصة يتابع تعهده في «تابع تبرعك»،
        // زي كود التبرع المالي بالظبط.
        var referenceCode = await DonationReferenceCodeFactory.NextInKindAsync(
            donationRepository, inKindDonationRepository, ct);

        donation = new InKindDonation(
            request.DonorId,
            request.CaseItemId,
            request.Condition,
            request.Quantity,
            request.EvidencePhotoUrl,
            request.IsAnonymous,
            referenceCode
        );

        donation.SetIdempotencyKey(idempotencyKey);
        await inKindDonationRepository.AddAsync(donation, ct);

        // الحفظ والـ commit جوه نفس الترانزاكشن اللي ماسكة قفل البند، فالقفل
        // ما بيتفكش إلا والتعهد الجديد بقى ظاهر لأي تعهد بعده.
        await unitOfWork.CommitTransactionAsync(ct);
        }
        catch (Exception ex) when (idempotencyKey != null && IdempotencyKey.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            var winner = await inKindDonationRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winner != null)
                return Result<Guid>.Success(winner.Id, "تم تسجيل التعهد، وهو مستني قبول الحكيم.");
            return Result<Guid>.Failure($"Pledge failed: {ex.Message}");
        }
        catch (Exception ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<Guid>.Failure($"Pledge failed: {ex.Message}");
        }

        // إشعار فوري وتحديث فوري للموبايل عبر SignalR (صامت وسلس).
        // مع الحدث اسم المتعهد واسم البند والكمية، عشان الشريط الطاير يعرضهم
        // من غير طلب تاني. الاسم الحقيقي بيروح للحكيم وللمتعهد نفسه بس،
        // ومجموعة الحالة بتاخد الاسم البديل لو التعهد مخفي.
        var donor = await userRepository.GetByIdAsync(request.DonorId, ct);

        await caseUpdateService.NotifyPledgeCreatedAsync(
            request.CaseId,
            request.CaseItemId,
            request.DonorId,
            donor?.FullName,
            item.Name,
            request.Quantity,
            request.IsAnonymous,
            donation.Id);

        // طابور مراجعة الحكيم: محفوظ وبادج فورًا، وpush مجمّع عند حد أو وقت
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<Guid>.Success(donation.Id, "تم تسجيل التعهد، وهو مستني قبول الحكيم.");
    }
}
