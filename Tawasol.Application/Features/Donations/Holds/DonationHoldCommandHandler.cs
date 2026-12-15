using MediatR;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Holds;

// حجز مبلغ التبرع المؤقت: سد ثغرة «اتنين شافوا تعليمات إنستاباي
// وحوّلوا، والأول اتقبل والتاني اترفض بعد ما فلوسه طلعت».
// كل عملية بتقفل صف الحالة الأول (نفس قفل التعهد)، فسباق نفس اللحظة
// بيتحسم واحد ورا التاني، والمتاح بيتحسب من المحصّل والتعهدات
// المستنية والحجوزات الحية مع بعض. البث بعد الـcommit بس، والـGET
// presence هو الاحتياطي لو SignalR وقع.
public class DonationHoldCommandHandler(
    ICaseRepository caseRepository,
    IDonationRepository donationRepository,
    IDonationHoldRepository holdRepository,
    ITransferMethodRepository transferMethodRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IOptions<DonationOptions> options,
    TimeProvider? timeProvider = null)
    : IRequestHandler<CreateDonationHoldCommand, DonationHoldOutcome>,
      IRequestHandler<HeartbeatDonationHoldCommand, DonationHoldOutcome>,
      IRequestHandler<CancelDonationHoldCommand, DonationHoldOutcome>,
      IRequestHandler<GetDonationPresenceQuery, DonationHoldOutcome>
{
    public const string CaseNotFound = "CASE_NOT_FOUND";
    public const string CaseNotOpen = "CASE_NOT_OPEN";
    public const string AmountInvalid = "AMOUNT_INVALID";
    public const string AmountExceedsAvailable = "AMOUNT_EXCEEDS_AVAILABLE";
    public const string TransferMethodRequired = "TRANSFER_METHOD_REQUIRED";
    public const string TransferMethodInvalid = TransferMethodSelection.InvalidError;
    public const string GuestDeviceRequired = "GUEST_DEVICE_REQUIRED";
    public const string HoldNotFound = "HOLD_NOT_FOUND";
    public const string HoldForbidden = "HOLD_FORBIDDEN";
    public const string HoldExpired = "HOLD_EXPIRED";
    public const string HoldNotActive = "HOLD_NOT_ACTIVE";
    public const string HoldAlreadyConverted = "HOLD_ALREADY_CONVERTED";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";

    private DateTime NowUtc => (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    private int HoldMinutes => Math.Max(1, options.Value.HoldMinutes);
    private int MaxExtensions => Math.Max(0, options.Value.HoldMaxExtensions);

    public async Task<DonationHoldOutcome> Handle(CreateDonationHoldCommand request, CancellationToken ct)
    {
        var ownerError = ValidateOwner(request.DonorId, request.GuestDeviceHash);
        if (ownerError is not null)
            return ownerError;

        if (request.Amount <= 0)
            return DonationHoldOutcome.Fail(AmountInvalid, "مبلغ الحجز لازم يكون أكبر من صفر.");

        // حدود الضيف هي هي حدود تبرعه: حجز أقل من الحد الأدنى مالوش
        // معنى، وحجز فوق السقف بيقفل مبلغ مش هيقدر يأكده أصلاً.
        var isGuest = !request.DonorId.HasValue;
        if (isGuest && (request.Amount < options.Value.GuestMinAmount
                        || request.Amount > options.Value.GuestMaxAmount))
            return DonationHoldOutcome.Fail(AmountInvalid,
                $"المبلغ لازم يكون بين {options.Value.GuestMinAmount} و{options.Value.GuestMaxAmount} جنيه.");

        // القناة إجبارية في عقد الحجز الجديد: مفيش عميل قديم هنا،
        // والحجز من غير قناة معناه تعليمات تحويل مش معروفة.
        if (request.TransferMethodId is null || request.TransferMethodId.Value == Guid.Empty)
            return DonationHoldOutcome.Fail(TransferMethodRequired,
                "اختار قناة الدفع الأول عشان نحجز المبلغ.");

        var (transferMethod, transferError) = await TransferMethodSelection.ResolveAsync(
            transferMethodRepository, request.TransferMethodId, ct);
        if (transferError is not null || transferMethod is null)
            return DonationHoldOutcome.Fail(TransferMethodInvalid,
                TransferMethodSelection.InvalidMessage);

        var ownerKey = DonationHold.OwnerKeyFor(request.DonorId, request.GuestDeviceHash);
        var idempotencyKey = IdempotencyKey.Scope($"hold:{ownerKey}", request.IdempotencyKey);
        var now = NowUtc;

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            // قفل صف الحالة قبل أي قراءة: حجزين في نفس اللحظة على آخر
            // مبلغ بيتنفذوا واحد ورا التاني، وواحد بس بيكسب.
            var @case = await caseRepository.GetByIdForUpdateAsync(request.CaseId, ct);
            if (!IsVisible(@case, request.IsHakim))
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationHoldOutcome.Fail(CaseNotFound, "الحالة مش موجودة.");
            }

            var holds = await holdRepository.ListActiveByCaseAsync(@case!.Id, ct);
            var expiredChanged = DonationHoldPresence.ExpireStale(holds, now);
            var live = DonationHoldPresence.Live(holds, now);
            var pending = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
            var presence = DonationHoldPresence.From(@case, pending, live, now);

            // إعادة محاولة بنفس المفتاح: نفس الحجز يرجع، ومفتاح اتستخدم
            // لطلب مختلف بيترفض بدل ما يرجّع حجز مش بتاع الطلب ده.
            if (idempotencyKey is not null
                && await holdRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct) is { } replay)
            {
                var outcome = ReplayOutcome(replay, request, presence);
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presence);
                return outcome;
            }

            if (@case.Status != CaseStatus.Published)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presence);
                return DonationHoldOutcome.Fail(CaseNotOpen,
                    "الحالة مقفولة أو اكتملت ومابتقبلش حجوزات.", presence);
            }

            // حجز نشط لنفس الشخص على نفس الحالة: الجديد بيعدّل القديم
            // في مكانه بنفس الـholdId (قرار موثق في الـPR)، ومفيش حجزين
            // نشطين لنفس الشخص أبداً. نفس المبلغ والقناة = نفس الحجز.
            var own = live.FirstOrDefault(h => h.OwnerKey == ownerKey);
            var heldByOthers = live.Where(h => h.OwnerKey != ownerKey).Sum(h => h.Amount);
            var availableForMe = Math.Max(0m, presence.RemainingAmount - heldByOthers);

            if (request.Amount > availableForMe)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presence);
                return DonationHoldOutcome.Fail(AmountExceedsAvailable,
                    $"المبلغ أكبر من المتاح دلوقتي ({presence.AvailableAmount}). " +
                    "ممكن متبرع تاني بيحوّل في نفس الوقت، جرّب مبلغ أقل أو استنى شوية.",
                    presence);
            }

            DonationHold hold;
            var changed = expiredChanged;
            if (own is not null)
            {
                hold = own;
                if (own.Amount != request.Amount || own.TransferMethodId != transferMethod.Id)
                {
                    hold.Amend(request.Amount, transferMethod, now, HoldMinutes);
                    changed = true;
                }
            }
            else
            {
                hold = new DonationHold(
                    @case.Id, request.DonorId, request.GuestFingerprint, request.GuestDeviceHash,
                    request.Amount, transferMethod, now, HoldMinutes, idempotencyKey);
                await holdRepository.AddAsync(hold, ct);
                live.Add(hold);
                changed = true;
            }

            var after = DonationHoldPresence.From(@case, pending, live, now);
            await unitOfWork.CommitTransactionAsync(ct);
            if (changed)
                await DonationHoldPresence.PublishAsync(caseUpdateService, after);

            return DonationHoldOutcome.Ok(ToDto(hold, after),
                "اتحجز مبلغك مؤقتاً. حوّل وارفع الإيصال قبل ما المهلة تخلص.");
        }
        catch (Exception ex) when (idempotencyKey is not null && IdempotencyKey.IsUniqueViolation(ex))
        {
            // سباق طلبين بنفس المفتاح: الفهرس الفريد حسمه، واللي كسب يرجع
            await unitOfWork.RollbackTransactionAsync(ct);
            var winner = await holdRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winner is not null)
            {
                var presence = await ReadPresenceAsync(winner.CaseId, ct);
                return ReplayOutcome(winner, request, presence);
            }
            throw;
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<DonationHoldOutcome> Handle(HeartbeatDonationHoldCommand request, CancellationToken ct)
    {
        var ownerError = ValidateOwner(request.DonorId, request.GuestDeviceHash);
        if (ownerError is not null)
            return ownerError;

        var now = NowUtc;
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var @case = await caseRepository.GetByIdForUpdateAsync(request.CaseId, ct);
            if (@case is null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationHoldOutcome.Fail(CaseNotFound, "الحالة مش موجودة.");
            }

            var holds = await holdRepository.ListActiveByCaseAsync(@case.Id, ct);
            var expiredChanged = DonationHoldPresence.ExpireStale(holds, now);
            var live = DonationHoldPresence.Live(holds, now);
            var pending = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
            var presence = DonationHoldPresence.From(@case, pending, live, now);

            var hold = holds.FirstOrDefault(h => h.Id == request.HoldId)
                       ?? await holdRepository.GetByIdAsync(request.HoldId, ct);
            var holdError = ValidateHold(hold, request.CaseId, request.DonorId, request.GuestDeviceHash, presence);
            if (holdError is not null)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presence);
                return holdError;
            }

            if (hold!.Status == DonationHoldStatus.Expired)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presence);
                return DonationHoldOutcome.Fail(HoldExpired,
                    "مهلة الحجز خلصت والمبلغ رجع متاح. احجز من جديد لو لسه هتحوّل.", presence);
            }

            if (hold.Status != DonationHoldStatus.Active)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presence);
                return DonationHoldOutcome.Fail(HoldNotActive, "الحجز ده مش نشط.", presence);
            }

            // التمديد بيحصل بس لما المهلة قربت تخلص ولسه فيه تمديدات:
            // لو خلصت التمديدات الرد نجاح بنفس المهلة، والموبايل شايف
            // العدّاد وبيعرف إن مفيش تمديد تاني.
            hold.TryExtend(now, HoldMinutes, MaxExtensions);
            var after = DonationHoldPresence.From(@case, pending, live, now);
            await unitOfWork.CommitTransactionAsync(ct);
            if (expiredChanged)
                await DonationHoldPresence.PublishAsync(caseUpdateService, after);

            return DonationHoldOutcome.Ok(ToDto(hold, after), "الحجز لسه نشط.");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<DonationHoldOutcome> Handle(CancelDonationHoldCommand request, CancellationToken ct)
    {
        var ownerError = ValidateOwner(request.DonorId, request.GuestDeviceHash);
        if (ownerError is not null)
            return ownerError;

        var now = NowUtc;
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var @case = await caseRepository.GetByIdForUpdateAsync(request.CaseId, ct);
            if (@case is null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationHoldOutcome.Fail(CaseNotFound, "الحالة مش موجودة.");
            }

            var holds = await holdRepository.ListActiveByCaseAsync(@case.Id, ct);
            var expiredChanged = DonationHoldPresence.ExpireStale(holds, now);

            var hold = holds.FirstOrDefault(h => h.Id == request.HoldId)
                       ?? await holdRepository.GetByIdAsync(request.HoldId, ct);

            var pending = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
            var presenceBefore = DonationHoldPresence.From(
                @case, pending, DonationHoldPresence.Live(holds, now), now);

            var holdError = ValidateHold(hold, request.CaseId, request.DonorId, request.GuestDeviceHash, presenceBefore);
            if (holdError is not null)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presenceBefore);
                return holdError;
            }

            if (hold!.Status == DonationHoldStatus.Converted)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                if (expiredChanged)
                    await DonationHoldPresence.PublishAsync(caseUpdateService, presenceBefore);
                return DonationHoldOutcome.Fail(HoldAlreadyConverted,
                    "الحجز ده اتحوّل لتعهد خلاص ومايتلغيش من هنا.", presenceBefore);
            }

            // إلغاء حجز منتهي/ملغي أصلاً نجاح: النتيجة واحدة، المبلغ متاح
            var cancelledNow = hold.Status == DonationHoldStatus.Active;
            if (cancelledNow)
                hold.Cancel(now);

            var live = DonationHoldPresence.Live(holds, now);
            var after = DonationHoldPresence.From(@case, pending, live, now);
            await unitOfWork.CommitTransactionAsync(ct);
            if (cancelledNow || expiredChanged)
                await DonationHoldPresence.PublishAsync(caseUpdateService, after);

            return DonationHoldOutcome.OkPresence(after, "اتلغى الحجز والمبلغ رجع متاح.");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<DonationHoldOutcome> Handle(GetDonationPresenceQuery request, CancellationToken ct)
    {
        var now = NowUtc;
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var @case = await caseRepository.GetByIdForUpdateAsync(request.CaseId, ct);
            if (!IsVisible(@case, request.IsHakim)
                || (!request.IsHakim
                    && @case!.Status is not (CaseStatus.Published or CaseStatus.Fulfilled)))
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationHoldOutcome.Fail(CaseNotFound, "الحالة مش موجودة.");
            }

            var holds = await holdRepository.ListActiveByCaseAsync(@case!.Id, ct);
            var expiredChanged = DonationHoldPresence.ExpireStale(holds, now);
            var pending = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
            var presence = DonationHoldPresence.From(@case, pending, holds, now);

            await unitOfWork.CommitTransactionAsync(ct);
            if (expiredChanged)
                await DonationHoldPresence.PublishAsync(caseUpdateService, presence);

            return DonationHoldOutcome.OkPresence(presence, "تم جلب حضور المتبرعين.");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    private DonationHoldOutcome ReplayOutcome(
        DonationHold replay, CreateDonationHoldCommand request, DonationPresenceDto? presence)
    {
        if (replay.CaseId != request.CaseId
            || replay.Amount != request.Amount
            || replay.TransferMethodId != request.TransferMethodId)
            return DonationHoldOutcome.Fail(IdempotencyKeyReused,
                "مفتاح منع التكرار ده اتستخدم لطلب حجز مختلف.", presence);

        var now = NowUtc;
        if (replay.IsLiveAt(now) && presence is not null)
            return DonationHoldOutcome.Ok(ToDto(replay, presence), "الحجز موجود أصلاً.");

        return replay.Status switch
        {
            DonationHoldStatus.Converted => DonationHoldOutcome.Fail(HoldAlreadyConverted,
                "الحجز ده اتحوّل لتعهد خلاص.", presence),
            DonationHoldStatus.Cancelled => DonationHoldOutcome.Fail(HoldNotActive,
                "الحجز ده اتلغى. احجز من جديد بمفتاح جديد.", presence),
            _ => DonationHoldOutcome.Fail(HoldExpired,
                "مهلة الحجز خلصت. احجز من جديد بمفتاح جديد.", presence)
        };
    }

    private async Task<DonationPresenceDto?> ReadPresenceAsync(Guid caseId, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(caseId, ct);
        if (@case is null)
            return null;
        var holds = await holdRepository.ListActiveByCaseAsync(caseId, ct);
        var pending = await donationRepository.SumPendingByCaseAsync(caseId, ct);
        return DonationHoldPresence.From(@case, pending, holds, NowUtc);
    }

    private static bool IsVisible(Case? @case, bool isHakim) =>
        @case is not null
        && !@case.IsAwaitingIdentity
        && (@case.IsPublished || isHakim);

    private static DonationHoldOutcome? ValidateOwner(Guid? donorId, string? guestDeviceHash)
    {
        var hasUser = donorId.HasValue && donorId.Value != Guid.Empty;
        var hasGuest = !string.IsNullOrWhiteSpace(guestDeviceHash);
        if (hasUser && !hasGuest)
            return null;
        if (!hasUser && hasGuest)
            return null;
        // الضيف من غير معرّف جهاز هويته عنوان الشبكة بس، وده ممكن
        // يشاركه ناس تانية على نفس الشبكة فيعدّلوا/يلغوا حجز بعض.
        return DonationHoldOutcome.Fail(GuestDeviceRequired,
            "لازم الهيدر X-Device-Id عشان نحجز مبلغ لضيف.");
    }

    private static DonationHoldOutcome? ValidateHold(
        DonationHold? hold, Guid caseId, Guid? donorId, string? guestDeviceHash,
        DonationPresenceDto presence)
    {
        if (hold is null || hold.CaseId != caseId)
            return DonationHoldOutcome.Fail(HoldNotFound, "الحجز مش موجود.", presence);
        if (!hold.IsOwnedBy(donorId, guestDeviceHash))
            return DonationHoldOutcome.Fail(HoldForbidden, "الحجز ده مش بتاعك.", presence);
        return null;
    }

    private DonationHoldDto ToDto(DonationHold hold, DonationPresenceDto presence) =>
        new(hold.Id, hold.CaseId, hold.Amount, hold.ExpiresAtUtc,
            presence.RemainingAmount, presence.HeldAmount, presence.AvailableAmount,
            presence.ActiveDonorsCount, hold.ExtensionsUsed, MaxExtensions);
}
