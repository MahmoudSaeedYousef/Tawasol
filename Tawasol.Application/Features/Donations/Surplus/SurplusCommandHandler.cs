using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Surplus;

// حسم الفائض المسجل على المنصة بكود دفع، في أي نسبة من الحالة
// الأصلية (مش نطاق الطابور بس): تحويل فعلي لحالة مختارة بموافقة
// المتبرع بنفس التبرع والإيصال، أو طلب استرداد قابل للمتابعة عند
// الحكيم بالكود لحد ما يؤكد الاسترداد بره التطبيق. كل حسم تحت
// قفل صف التبرع (وبعده قفل صف الحالة الجديدة في التحويل، نفس
// ترتيب الاعتماد) فمفيش نقل مكرر ولا تجاوز لمتبقي الحالة الجديدة.
public class SurplusCommandHandler(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    IDonationQueueRepository? queueRepository = null)
    : IRequestHandler<RedirectSurplusDonationCommand, Result<SurplusResolutionDto>>,
      IRequestHandler<RequestSurplusRefundCommand, Result<SurplusResolutionDto>>,
      IRequestHandler<MarkSurplusRefundedCommand, Result<SurplusResolutionDto>>
{
    public const string NotFound = "SURPLUS_NOT_FOUND";
    public const string Forbidden = "SURPLUS_FORBIDDEN";
    public const string NotSurplus = "SURPLUS_NOT_SURPLUS";
    public const string AlreadyResolved = "SURPLUS_ALREADY_RESOLVED";
    public const string TargetNotOpen = "SURPLUS_TARGET_NOT_OPEN";
    public const string AmountExceedsTarget = "SURPLUS_AMOUNT_EXCEEDS_TARGET_REMAINING";
    public const string TargetQueueActive = "SURPLUS_TARGET_QUEUE_ACTIVE";

    public async Task<Result<SurplusResolutionDto>> Handle(
        RedirectSurplusDonationCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var donation = await LoadForUpdateAsync(
                request.DonationId, request.PaymentCode, ct);
            var guard = Guard(donation, request.DonorId, request.IsHakim,
                request.PaymentCode);
            if (guard is not null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return guard;
            }

            // إعادة نفس التحويل (دوسة مكررة/إعادة إرسال) بترجع
            // نفس النتيجة من غير نقل تاني ولا خصم مكرر.
            if (donation!.SurplusResolution == SurplusResolutionStatus.Redirected
                && donation.SurplusRedirectedToCaseId == request.TargetCaseId)
            {
                var existingTarget = await caseRepository.GetByIdAsync(
                    request.TargetCaseId, ct);
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<SurplusResolutionDto>.Success(
                    Build(donation, existingTarget?.Title),
                    "الفائض اتحوّل للحالة دي خلاص بنفس كود الدفع، ومستني تأكيد الحكيم.");
            }
            if (!donation.IsSurplusAwaitingDecision)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return AlreadyResolvedFailure(donation);
            }

            var target = await caseRepository.GetByIdForUpdateAsync(
                request.TargetCaseId, ct);
            if (target is null || target.Status != CaseStatus.Published
                || !target.IsPublished || target.IsAwaitingIdentity)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<SurplusResolutionDto>.Failure(TargetNotOpen,
                    "الحالة اللي اخترتها مش مفتوحة للتبرع دلوقتي. اختار حالة تانية مشابهة، وفائضك محفوظ بكود الدفع.");
            }

            var pendingBefore = await donationRepository
                .SumPendingByCaseAsync(target.Id, ct);
            target.SetPledgedAmount(pendingBefore);
            var remaining = DonationQueueRules.Remaining(target, pendingBefore);
            var amount = donation.Amount ?? 0;
            if (amount > remaining)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<SurplusResolutionDto>.Failure(AmountExceedsTarget,
                    $"مبلغ الفائض أكبر من المتبقي على الحالة دي ({remaining} جنيه). اختار حالة تانية متبقيها يكفي، وفائضك محفوظ بكود الدفع.");
            }

            // طابور الحالة الجديدة: تحويل الفائض ما يسرقش دور حد
            // واقف في طابور آخر ٢٥٪. لو الطابور شغال وفيه حد حي
            // مش صاحب الفائض، التحويل بيستنى أو يختار حالة تانية.
            var entries = queueRepository is null
                ? new List<DonationQueueEntry>()
                : await queueRepository.ListLiveByCaseAsync(target.Id, ct);
            var normalized = DonationQueueRules.Normalize(
                target, pendingBefore, entries, DateTime.UtcNow);
            if (DonationQueueRules.QueueRequired(target, pendingBefore))
            {
                var othersLive = normalized.Live.Any(e =>
                    !e.IsOwnedBy(donation.DonorId, request.GuestDeviceHash));
                var ownActive = normalized.Live.Any(e =>
                    e.Status == DonationQueueEntryStatus.Active
                    && e.IsOwnedBy(donation.DonorId, request.GuestDeviceHash));
                if (othersLive && !ownActive)
                {
                    await unitOfWork.CommitTransactionAsync(ct);
                    if (normalized.Changed)
                        await DonationQueueRules.PublishAsync(caseUpdateService,
                            DonationQueueRules.BuildBroadcast(
                                target, pendingBefore, normalized.Live, "queue_updated"),
                            normalized.NewlyActivated);
                    return Result<SurplusResolutionDto>.Failure(TargetQueueActive,
                        "الحالة دي عليها طابور دفع شغال دلوقتي، وتحويل الفائض ما ينفعش يعدّي دور اللي واقفين. اختار حالة تانية مشابهة أو استنى، وفائضك محفوظ بكود الدفع.");
                }
            }

            target.AddPledge(amount);
            donation.RedirectSurplusToCase(target.Id, DateTime.UtcNow);
            var pendingAfter = pendingBefore + amount;
            var queueAfter = DonationQueueRules.Normalize(
                target, pendingAfter, entries, DateTime.UtcNow);

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // البث بعد الـcommit بس: الحكيم يشوف التعهد المحوّل في
            // مراجعته، وجمهور الحالة الجديدة يعرف المتبقي الجديد.
            await caseUpdateService.NotifyDonationPendingCreatedAsync(
                donation.Id, amount, donation.CaseId, donation.DonorId);
            // حسم الفائض نفسه: صاحب الفائض ومتابع الكود والحكيم
            await caseUpdateService.NotifySurplusRedirectedAsync(
                donation.CaseId, donation.Id, donation.DonorId);
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);
            var suggested = DonationQueueRules.Remaining(target, pendingAfter) <= 0
                ? await caseRepository.GetSuggestedOpenCaseAsync(target.Id, ct)
                : null;
            await DonationQueueRules.PublishAsync(caseUpdateService,
                DonationQueueRules.BuildBroadcast(target, pendingAfter, queueAfter.Live,
                    "surplus_redirected", suggested,
                    "فائض متبرع اتحوّل للحالة دي بموافقته، والدفع مؤقت ومستني تأكيد الحكيم."),
                queueAfter.NewlyActivated);
            if (target.IsAwaitingConfirmation)
                await caseUpdateService.NotifyCaseAwaitingConfirmationAsync(
                    target.Id, target.PledgedAmount, target.TargetAmount, target.Title);

            return Result<SurplusResolutionDto>.Success(
                Build(donation, target.Title),
                $"تم تحويل فائضك لحالة «{target.Title}» بنفس كود الدفع {donation.ReferenceCode}، وهو مستني تأكيد الحكيم.");
        }
        catch (DomainException ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<SurplusResolutionDto>.Failure(AlreadyResolved, ex.Message);
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<Result<SurplusResolutionDto>> Handle(
        RequestSurplusRefundCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var donation = await LoadForUpdateAsync(
                request.DonationId, request.PaymentCode, ct);
            var guard = Guard(donation, request.DonorId, request.IsHakim,
                request.PaymentCode);
            if (guard is not null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return guard;
            }
            if (!donation!.IsSurplusAwaitingDecision)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return AlreadyResolvedFailure(donation);
            }

            var changed = donation.RequestSurplusRefund(DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            // إشارة للحكيم وصاحب الفائض ومتابع الكود: عدد الطابور
            // ما اتغيرش فتحديثه لوحده ممكن ما يبعتش حاجة
            if (changed)
                await caseUpdateService.NotifySurplusRefundRequestedAsync(
                    donation.CaseId, donation.Id, donation.DonorId);
            if (changed && reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            return Result<SurplusResolutionDto>.Success(
                Build(donation, null),
                $"طلب الاسترداد اتسجل عند الحكيم بكود الدفع {donation.ReferenceCode}. تواصل مع الإدارة بالكود ده لمتابعة الاسترداد، وفلوسك محفوظة لحد ما يرجع لك المبلغ.");
        }
        catch (DomainException ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<SurplusResolutionDto>.Failure(AlreadyResolved, ex.Message);
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<Result<SurplusResolutionDto>> Handle(
        MarkSurplusRefundedCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var donation = await donationRepository
                .GetByIdForUpdateAsync(request.DonationId, ct);
            if (donation is null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<SurplusResolutionDto>.Failure(NotFound,
                    "التبرع مش موجود.");
            }
            if (!donation.IsSurplus)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<SurplusResolutionDto>.Failure(NotSurplus,
                    "التبرع ده مش فائض.");
            }
            if (donation.SurplusResolution == SurplusResolutionStatus.Refunded)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return Result<SurplusResolutionDto>.Success(
                    Build(donation, null),
                    "الفائض ده متسجل إنه اتسترد خلاص.");
            }
            if (!donation.IsSurplusAwaitingDecision)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return AlreadyResolvedFailure(donation);
            }

            donation.MarkSurplusRefunded(DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            await caseUpdateService.NotifySurplusRefundedAsync(
                donation.CaseId, donation.Id, donation.DonorId);
            if (reviewQueueNotifier is not null)
                await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

            return Result<SurplusResolutionDto>.Success(
                Build(donation, null),
                "اتسجل استرداد الفائض للمتبرع، وخرج من طابور المراجعة.");
        }
        catch (DomainException ex)
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            return Result<SurplusResolutionDto>.Failure(AlreadyResolved, ex.Message);
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    private async Task<Donation?> LoadForUpdateAsync(
        Guid? donationId, string? paymentCode, CancellationToken ct)
    {
        if (donationId.HasValue)
            return await donationRepository.GetByIdForUpdateAsync(donationId.Value, ct);
        if (!GuestReferenceCode.IsValid(paymentCode))
            return null;
        return await donationRepository.GetByReferenceCodeForUpdateAsync(
            GuestReferenceCode.Normalize(paymentCode!), ct);
    }

    // الصلاحية: الحكيم، أو صاحب الفائض المسجل من التوكن، أو
    // الضيف بكود الدفع. كود فائض مسجل لوحده ما يكفيش من غير
    // حساب صاحبه، عشان محدش يحرّك فلوس غيره بكود متسرب.
    private static Result<SurplusResolutionDto>? Guard(
        Donation? donation, Guid? donorId, bool isHakim, string? paymentCode)
    {
        if (donation is null)
            return Result<SurplusResolutionDto>.Failure(NotFound,
                "مفيش فائض بالبيانات دي. راجع كود الدفع وجرب تاني.");
        if (!donation.IsSurplus)
            return Result<SurplusResolutionDto>.Failure(NotSurplus,
                "التبرع ده مش فائض مستني قرار.");
        var authorized = isHakim
            || (donorId.HasValue && donation.DonorId == donorId.Value)
            || (donation.IsGuestDonation
                && GuestReferenceCode.IsValid(paymentCode)
                && string.Equals(donation.ReferenceCode,
                    GuestReferenceCode.Normalize(paymentCode!),
                    StringComparison.Ordinal));
        return authorized
            ? null
            : Result<SurplusResolutionDto>.Failure(Forbidden,
                "الفائض ده مش بتاعك، والحسم لصاحبه أو للحكيم بس.");
    }

    private static Result<SurplusResolutionDto> AlreadyResolvedFailure(
        Donation donation) =>
        Result<SurplusResolutionDto>.Failure(AlreadyResolved,
            $"الفائض ده اتحسم خلاص ({donation.SurplusResolution})، وماينفعش يتحسم تاني. كود الدفع {donation.ReferenceCode} للمتابعة مع الإدارة.");

    private static SurplusResolutionDto Build(Donation donation, string? caseTitle) =>
        new(
            donation.Id,
            donation.ReferenceCode,
            donation.Amount ?? 0,
            donation.IsSurplusAwaitingDecision,
            donation.IsSurplusAwaitingDecision ? donation.SurplusReason : null,
            donation.SurplusResolution.ToString(),
            donation.SurplusIntendedCaseId,
            donation.SurplusRedirectedToCaseId,
            caseTitle,
            donation.SurplusRefundRequestedAtUtc,
            donation.SurplusResolvedAtUtc,
            donation.IsSurplusAwaitingDecision
                ? DonationQueueConversion.SurplusOptions
                : Array.Empty<string>(),
            Status: donation.Status.ToString(),
            Outcome: DonationQueueConversion.OutcomeFor(donation),
            NeedsDonorChoice: donation.IsSurplusAwaitingDecision,
            ReasonCode: donation.IsSurplusAwaitingDecision
                ? donation.SurplusReason : null,
            Purpose: donation.DonationPurpose.ToString(),
            TransferMethodId: donation.TransferMethodId,
            TransferMethodKind: donation.TransferMethodKind,
            HasReceipt: !string.IsNullOrWhiteSpace(donation.ReceiptUrl),
            CreatedAt: donation.CreatedAt,
            ReferenceCode: donation.ReferenceCode,
            TrackingCode: donation.ReferenceCode,
            TrackingPath: DonationQueueConversion.TrackingPathFor(
                donation.ReferenceCode));
}
