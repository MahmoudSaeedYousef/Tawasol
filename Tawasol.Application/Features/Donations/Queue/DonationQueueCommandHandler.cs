using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Idempotency;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queue;

// طابور دفع الحالة تحت قفل صفها: سباق الدخول والدور بيتحسم واحد
// ورا التاني وواحد بس نشط. الانتهاء والترقية من الباك.
public class DonationQueueCommandHandler(
    IDonationQueueRepository queueRepository,
    ICaseRepository caseRepository,
    IDonationRepository donationRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    TimeProvider? timeProvider = null)
    : IRequestHandler<JoinDonationQueueCommand, DonationQueueOutcome>,
      IRequestHandler<HeartbeatDonationQueueCommand, DonationQueueOutcome>,
      IRequestHandler<LeaveDonationQueueCommand, DonationQueueOutcome>,
      IRequestHandler<GetDonationQueueStatusQuery, DonationQueueOutcome>
{
    public const string CaseNotFound = "CASE_NOT_FOUND";
    public const string CaseNotOpen = "CASE_NOT_OPEN";
    public const string CaseCompleted = "CASE_COMPLETED";
    public const string QueueEntryNotFound = "QUEUE_ENTRY_NOT_FOUND";
    public const string QueueEntryForbidden = "QUEUE_ENTRY_FORBIDDEN";
    public const string DeviceRequired = "DEVICE_REQUIRED";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";

    public async Task<DonationQueueOutcome> Handle(JoinDonationQueueCommand request, CancellationToken ct)
    {
        var ownerKey = DonationQueueEntry.OwnerKeyFor(request.DonorId, request.GuestDeviceHash);
        string? idempotencyKey;
        try
        {
            idempotencyKey = IdempotencyKey.Scope($"queue-join:{request.CaseId}:{ownerKey}", request.IdempotencyKey);
        }
        catch (ArgumentException ex)
        {
            return DonationQueueOutcome.Fail("IDEMPOTENCY_KEY_INVALID", ex.Message);
        }

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var loaded = await LoadCaseAsync(request.CaseId, request.IsHakim, ct);
            if (loaded.Error is not null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return loaded.Error;
            }
            var (@case, pending) = (loaded.Case!, loaded.Pending);
            var now = NowUtc();
            var entries = await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
            var normalized = DonationQueueRules.Normalize(@case, pending, entries, now);
            var live = normalized.Live;

            if (idempotencyKey is not null
                && await queueRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct) is { } replay)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                await PublishIfChangedAsync(@case, pending, live, normalized, "queue_updated");
                return DonationQueueOutcome.Ok(await BuildStatusAsync(@case, pending, live, replay, now, ct));
            }

            if (@case.Status == CaseStatus.Fulfilled)
            {
                await unitOfWork.CommitTransactionAsync(ct);
                var done = await BuildStatusAsync(@case, pending, live, null, now, ct);
                return DonationQueueOutcome.Fail(CaseCompleted,
                    "الحالة دي اكتملت. تقدر تكمل على حالة تانية مقترحة.", done);
            }

            if (!DonationQueueRules.QueueRequired(@case, pending))
            {
                await unitOfWork.CommitTransactionAsync(ct);
                await PublishIfChangedAsync(@case, pending, live, normalized, "queue_opened");
                return DonationQueueOutcome.Ok(await BuildStatusAsync(@case, pending, live, null, now, ct));
            }

            var own = live.FirstOrDefault(e => e.IsOwnedBy(request.DonorId, request.GuestDeviceHash));
            var joined = false;
            if (own is null)
            {
                own = new DonationQueueEntry(@case.Id, request.DonorId, request.GuestFingerprint,
                    request.GuestDeviceHash, now, idempotencyKey);
                await queueRepository.AddAsync(own, ct);
                entries.Add(own);
                joined = true;
                normalized = DonationQueueRules.Normalize(@case, pending, entries, now);
                live = normalized.Live;
            }
            else
            {
                own.Touch(now);
            }

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);

            if (joined || normalized.Changed)
            {
                await DonationQueueRules.PublishAsync(caseUpdateService,
                    DonationQueueRules.BuildBroadcast(@case, pending, live,
                        own.Status == DonationQueueEntryStatus.Active ? "turn_started" : "queue_joined"),
                    normalized.NewlyActivated);
            }

            return DonationQueueOutcome.Ok(await BuildStatusAsync(@case, pending, live, own, now, ct));
        }
        catch (Exception ex) when (idempotencyKey != null && IdempotencyKey.IsUniqueViolation(ex))
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            var winner = await queueRepository.GetByIdempotencyKeyAsync(idempotencyKey, ct);
            if (winner is null)
                throw;
            return await StatusForEntryAsync(winner, ct);
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<DonationQueueOutcome> Handle(HeartbeatDonationQueueCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var loaded = await LoadCaseAsync(request.CaseId, false, ct);
            if (loaded.Error is not null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return loaded.Error;
            }
            var (@case, pending) = (loaded.Case!, loaded.Pending);
            var now = NowUtc();
            var entry = await queueRepository.GetByIdAsync(request.QueueEntryId, ct);
            if (entry is null || entry.CaseId != @case.Id)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationQueueOutcome.Fail(QueueEntryNotFound, "مكانك في الطابور مش موجود.");
            }
            if (!entry.IsOwnedBy(request.DonorId, request.GuestDeviceHash))
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationQueueOutcome.Fail(QueueEntryForbidden, "المكان ده مش بتاعك.");
            }

            var entries = await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
            if (entries.All(e => e.Id != entry.Id))
                entries.Add(entry);
            var normalized = DonationQueueRules.Normalize(@case, pending, entries, now);
            if (entry.IsLive)
                entry.Touch(now);

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);
            await PublishIfChangedAsync(@case, pending, normalized.Live, normalized,
                normalized.NewlyActivated is not null ? "turn_started" : "turn_expired");

            return DonationQueueOutcome.Ok(
                await BuildStatusAsync(@case, pending, normalized.Live, entry, now, ct));
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<DonationQueueOutcome> Handle(LeaveDonationQueueCommand request, CancellationToken ct)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var loaded = await LoadCaseAsync(request.CaseId, false, ct);
            if (loaded.Error is not null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return loaded.Error;
            }
            var (@case, pending) = (loaded.Case!, loaded.Pending);
            var now = NowUtc();
            var entry = await queueRepository.GetByIdAsync(request.QueueEntryId, ct);
            if (entry is null || entry.CaseId != @case.Id)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationQueueOutcome.Fail(QueueEntryNotFound, "مكانك في الطابور مش موجود.");
            }
            if (!entry.IsOwnedBy(request.DonorId, request.GuestDeviceHash))
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return DonationQueueOutcome.Fail(QueueEntryForbidden, "المكان ده مش بتاعك.");
            }

            var wasActive = entry.Status == DonationQueueEntryStatus.Active;
            entry.Leave(now);
            var entries = await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
            if (entries.All(e => e.Id != entry.Id))
                entries.Add(entry);
            var normalized = DonationQueueRules.Normalize(@case, pending, entries, now);

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);
            await DonationQueueRules.PublishAsync(caseUpdateService,
                DonationQueueRules.BuildBroadcast(@case, pending, normalized.Live,
                    normalized.NewlyActivated is not null ? "turn_started" : "queue_left"),
                normalized.NewlyActivated);

            return DonationQueueOutcome.Ok(await BuildStatusAsync(
                @case, pending, normalized.Live, entry, now, ct,
                wasActive
                    ? "قفلت قبل ما تدفع، فدورك انتهى والدور اتنقل للي بعدك. لو دخلت تاني هتبقى في آخر الطابور."
                    : null));
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task<DonationQueueOutcome> Handle(GetDonationQueueStatusQuery request, CancellationToken ct)
    {
        // قراءة الحالة بتتكرر بالـpolling، فمش لازم تاخد قفل صف الحالة
        // (UPDLOCK) وتزاحم التبرع نفسه لو مفيش انتهاء/ترقية دور محتاجة
        // تتكتب. المسار السريع قراءة بس، وأي تغيير محتاج تطبيع بيقع
        // للمسار المقفول تحت، وجوب الانتهاء بيحرك الطابور كل ١٥ ثانية.
        var lightCase = await caseRepository.GetWithAttachmentsAsync(request.CaseId, ct);
        if (lightCase is not null)
        {
            if (!request.IsHakim && (lightCase.IsAwaitingIdentity || !lightCase.IsPublished))
                return DonationQueueOutcome.Fail(CaseNotFound, "الحالة مش موجودة.");
            var lightPending = await donationRepository.SumPendingByCaseAsync(lightCase.Id, ct);
            lightCase.SetPledgedAmount(lightPending);
            var lightNow = NowUtc();
            var lightEntries = DonationQueueRules.Ordered(
                (await queueRepository.ListLiveByCaseAsync(lightCase.Id, ct))
                .Where(e => e.IsLive));
            var lightRemaining = DonationQueueRules.Remaining(lightCase, lightPending);
            var lightQueueRequired = DonationQueueRules.QueueRequired(lightCase, lightPending)
                && lightCase.Status == CaseStatus.Published;
            var needsNormalize =
                (lightEntries.Count > 0 && !lightQueueRequired)
                || lightEntries.Any(e => e.IsTurnExpiredAt(lightNow) || e.IsStaleAt(lightNow))
                || (lightRemaining <= 0
                    && lightEntries.Any(e => e.Status == DonationQueueEntryStatus.Active))
                || (lightQueueRequired && lightRemaining > 0
                    && !lightEntries.Any(e => e.Status == DonationQueueEntryStatus.Active)
                    && lightEntries.Any(e => e.Status == DonationQueueEntryStatus.Waiting));
            if (!needsNormalize)
            {
                var lightOwn = await OwnEntryAsync(
                    lightCase.Id, request.DonorId, request.GuestDeviceHash,
                    lightEntries, ct);
                return DonationQueueOutcome.Ok(await BuildStatusAsync(
                    lightCase, lightPending, lightEntries, lightOwn, lightNow, ct));
            }
        }

        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var loaded = await LoadCaseAsync(request.CaseId, request.IsHakim, ct);
            if (loaded.Error is not null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return loaded.Error;
            }
            var (@case, pending) = (loaded.Case!, loaded.Pending);
            var now = NowUtc();
            var entries = await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
            var normalized = DonationQueueRules.Normalize(@case, pending, entries, now);

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);
            await PublishIfChangedAsync(@case, pending, normalized.Live, normalized,
                normalized.NewlyActivated is not null ? "turn_started" : "turn_expired");

            // entries قبل التطبيع فيها مكان صاحب الطلب لو كان حي
            // وانتهى دلوقتي، وOwnEntryAsync بيكمل بأحدث مكان له لو
            // انتهى من قبل، بدل waiting وهمية بصفر قدامه.
            var own = await OwnEntryAsync(
                @case.Id, request.DonorId, request.GuestDeviceHash,
                entries, ct);

            return DonationQueueOutcome.Ok(
                await BuildStatusAsync(@case, pending, normalized.Live, own, now, ct));
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    public async Task MaintainCaseAsync(Guid caseId, CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var @case = await caseRepository.GetByIdForUpdateAsync(caseId, ct);
            if (@case is null)
            {
                await unitOfWork.RollbackTransactionAsync(ct);
                return;
            }
            var pending = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
            @case.SetPledgedAmount(pending);
            var now = NowUtc();
            var entries = await queueRepository.ListLiveByCaseAsync(@case.Id, ct);
            var normalized = DonationQueueRules.Normalize(@case, pending, entries, now);

            await unitOfWork.SaveChangesAsync(ct);
            await unitOfWork.CommitTransactionAsync(ct);
            await PublishIfChangedAsync(@case, pending, normalized.Live, normalized,
                normalized.NewlyActivated is not null ? "turn_started" : "turn_expired");
        }
        catch
        {
            await unitOfWork.RollbackTransactionAsync(ct);
            throw;
        }
    }

    // مكان صاحب الطلب: الحي لو موجود، وإلا أحدث مكان له لو انتهى
    // أو اكتمل، عشان GET الحالة بعد انتهاء المهلة يقول «منتهي»
    // بحقولها الكاملة (المتبقي واكتمال الحالة) بدل waiting وهمية
    // بصفر قدامه ورقمه ١. اللي خرج أو اتحرر ما يرجعش كأنه لسه
    // في الطابور.
    private async Task<DonationQueueEntry?> OwnEntryAsync(
        Guid caseId, Guid? donorId, string? guestDeviceHash,
        IEnumerable<DonationQueueEntry> known, CancellationToken ct)
    {
        if (!donorId.HasValue && string.IsNullOrWhiteSpace(guestDeviceHash))
            return null;
        var own = known.FirstOrDefault(e => e.IsOwnedBy(donorId, guestDeviceHash));
        if (own is not null)
            return own;
        var latest = await queueRepository.GetLatestByOwnerAsync(
            caseId, DonationQueueEntry.OwnerKeyFor(donorId, guestDeviceHash), ct);
        return latest?.Status is DonationQueueEntryStatus.Expired
            or DonationQueueEntryStatus.Completed
            ? latest
            : null;
    }

    private DateTime NowUtc() => (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    private async Task<(Case? Case, decimal Pending, DonationQueueOutcome? Error)> LoadCaseAsync(
        Guid caseId, bool isHakim, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdForUpdateAsync(caseId, ct);
        if (@case is null)
            return (null, 0m, DonationQueueOutcome.Fail(CaseNotFound, "الحالة مش موجودة."));
        if (!isHakim && (@case.IsAwaitingIdentity || !@case.IsPublished))
            return (null, 0m, DonationQueueOutcome.Fail(CaseNotFound, "الحالة مش موجودة."));
        var pending = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
        @case.SetPledgedAmount(pending);
        return (@case, pending, null);
    }

    private async Task<DonationQueueStatusDto> BuildStatusAsync(
        Case @case, decimal pending, List<DonationQueueEntry> live,
        DonationQueueEntry? own, DateTime now, CancellationToken ct, string? message = null)
    {
        var remaining = DonationQueueRules.Remaining(@case, pending);
        var suggested = remaining <= 0 || @case.Status == CaseStatus.Fulfilled
            ? await caseRepository.GetSuggestedOpenCaseAsync(@case.Id, ct)
            : null;
        return DonationQueueRules.BuildStatus(@case, pending, live, own, now, suggested, message);
    }

    private async Task PublishIfChangedAsync(
        Case @case, decimal pending, List<DonationQueueEntry> live,
        DonationQueueRules.NormalizeResult normalized, string reason)
    {
        if (!normalized.Changed)
            return;
        await DonationQueueRules.PublishAsync(caseUpdateService,
            DonationQueueRules.BuildBroadcast(@case, pending, live, reason),
            normalized.NewlyActivated);
    }

    private async Task<DonationQueueOutcome> StatusForEntryAsync(DonationQueueEntry entry, CancellationToken ct)
    {
        var @case = await caseRepository.GetByIdAsync(entry.CaseId, ct);
        if (@case is null)
            return DonationQueueOutcome.Fail(CaseNotFound, "الحالة مش موجودة.");
        var pending = await donationRepository.SumPendingByCaseAsync(@case.Id, ct);
        var live = DonationQueueRules.Ordered(
            (await queueRepository.ListLiveByCaseAsync(@case.Id, ct)).Where(e => e.IsLive));
        return DonationQueueOutcome.Ok(
            await BuildStatusAsync(@case, pending, live, entry, NowUtc(), ct));
    }
}
