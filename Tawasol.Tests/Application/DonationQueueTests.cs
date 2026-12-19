using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Features.Donations.Commands.RejectDonation;
using Tawasol.Application.Features.Donations.Queue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// طابور دفع الحالة عند باقي ٢٥٪ أو أقل ومسار الفائض.
// ملحوظة صدق: اختبار السباق بيحاكي تسلسل قفل صف الحالة بـsemaphore
// وبيثبت «واحد بس نشط». قفل SQL الحقيقي (UPDLOCK, ROWLOCK) مش
// بيشتغل في CI لأنه مفيش SQL Server في الاختبارات.
public class DonationQueueTests
{
    private sealed class FakeTimeProvider(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class SerializingUnitOfWork : IUnitOfWork
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private bool _held;
        public async Task BeginTransactionAsync(CancellationToken ct = default)
        {
            await _gate.WaitAsync(ct);
            _held = true;
        }
        public Task CommitTransactionAsync(CancellationToken ct = default) => Release();
        public Task RollbackTransactionAsync(CancellationToken ct = default) => Release();
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
        private Task Release()
        {
            if (_held)
            {
                _held = false;
                _gate.Release();
            }
            return Task.CompletedTask;
        }
        public void Dispose() => _gate.Dispose();
    }

    private sealed class Harness
    {
        public required Case Case { get; init; }
        public required TransferMethod Method { get; init; }
        public required List<DonationQueueEntry> Entries { get; init; }
        public required List<Donation> Donations { get; init; }
        public required List<DonationQueueChangedDto> Broadcasts { get; init; }
        public required FakeTimeProvider Time { get; init; }
        public required DonationQueueCommandHandler Queue { get; init; }
        public required DonateCommandHandler Donate { get; init; }
        public required GuestDonateCommandHandler Guest { get; init; }
        public required Mock<ICaseRepository> Cases { get; init; }
        public required Mock<IDonationRepository> DonationRepo { get; init; }
        public required Mock<IDonationQueueRepository> QueueRepo { get; init; }
        public required Mock<ICaseUpdateService> Updates { get; init; }
    }

    private static Harness Build(decimal target = 1_000m, decimal collected = 800m)
    {
        var @case = new Case("عملية", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        @case.CollectedAmount = collected;

        var method = new TransferMethod("InstaPay", "user@example", null, 1);
        var entries = new List<DonationQueueEntry>();
        var donations = new List<Donation>();
        var broadcasts = new List<DonationQueueChangedDto>();
        var time = new FakeTimeProvider(DateTime.UtcNow);
        var unitOfWork = new SerializingUnitOfWork();
        var options = Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false });

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(async (Guid id, CancellationToken _) =>
            {
                await Task.Delay(10);
                return id == @case.Id ? @case : null;
            });
        cases.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == @case.Id ? @case : null);
        cases.Setup(r => r.GetWithAttachmentsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == @case.Id ? @case : null);
        cases.Setup(r => r.GetSuggestedOpenCaseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Case?)null);

        var donationRepo = new Mock<IDonationRepository>();
        donationRepo.Setup(r => r.SumPendingByCaseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => donations
                .Where(d => d.CaseId == id && d.Status == DonationStatus.Pending)
                .Sum(d => d.Amount ?? 0));
        donationRepo.Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Callback((Donation d, CancellationToken _) => donations.Add(d))
            .Returns(Task.CompletedTask);
        donationRepo.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) =>
                donations.FirstOrDefault(d => d.IdempotencyKey == key));
        donationRepo.Setup(r => r.CountGuestDonationsAsync(
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        donationRepo.Setup(r => r.ReferenceCodeExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var queueRepo = new Mock<IDonationQueueRepository>();
        queueRepo.Setup(r => r.AddAsync(It.IsAny<DonationQueueEntry>(), It.IsAny<CancellationToken>()))
            .Callback((DonationQueueEntry e, CancellationToken _) => { lock (entries) entries.Add(e); })
            .Returns(Task.CompletedTask);
        queueRepo.Setup(r => r.ListLiveByCaseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
            {
                lock (entries)
                    return entries.Where(e => e.CaseId == id && e.IsLive)
                        .OrderBy(e => e.JoinedAtUtc).ToList();
            });
        queueRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => entries.FirstOrDefault(e => e.Id == id));
        queueRepo.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) =>
                entries.FirstOrDefault(e => e.IdempotencyKey == key));
        queueRepo.Setup(r => r.GetLatestByOwnerAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, string ownerKey, CancellationToken _) =>
            {
                lock (entries)
                    return entries
                        .Where(e => e.CaseId == id && e.OwnerKey == ownerKey)
                        .OrderByDescending(e => e.JoinedAtUtc)
                        .FirstOrDefault();
            });
        queueRepo.Setup(r => r.GetAudienceDonorIdsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => entries
                .Where(e => e.CaseId == id && e.DonorId.HasValue)
                .Select(e => e.DonorId!.Value).Distinct().ToList());

        var transferRepo = new Mock<ITransferMethodRepository>();
        transferRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == method.Id ? method : null);

        var updates = new Mock<ICaseUpdateService>();
        updates.Setup(s => s.NotifyDonationQueueChangedAsync(It.IsAny<DonationQueueChangedDto>()))
            .Callback((DonationQueueChangedDto q) => broadcasts.Add(q))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyDonationQueueTurnStartedAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime?>()))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyDonationPendingCreatedAsync(
                It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyCaseAwaitingConfirmationAsync(
                It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string?>()))
            .Returns(Task.CompletedTask);

        var files = new Mock<IFileService>();
        files.Setup(f => f.SaveFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("/uploads/receipts/r1.jpg");
        files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/receipts/r1.jpg", "image/jpeg"));

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Device-Id"] = "device-1";
        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(httpContext);

        return new Harness
        {
            Case = @case, Method = method, Entries = entries, Donations = donations,
            Broadcasts = broadcasts, Time = time, Cases = cases,
            DonationRepo = donationRepo, QueueRepo = queueRepo, Updates = updates,
            Queue = new DonationQueueCommandHandler(
                queueRepo.Object, cases.Object, donationRepo.Object,
                unitOfWork, updates.Object, time),
            Donate = new DonateCommandHandler(
                donationRepo.Object, cases.Object, unitOfWork, files.Object,
                updates.Object, options, null, transferRepo.Object, queueRepo.Object),
            Guest = new GuestDonateCommandHandler(
                cases.Object, donationRepo.Object, files.Object, unitOfWork,
                updates.Object, options, accessor.Object, null, transferRepo.Object, queueRepo.Object)
        };
    }

    private static JoinDonationQueueCommand Join(Harness h, Guid donor, string? key = null) =>
        new(h.Case.Id, donor, null, null, false, key);

    private static FileModel Receipt() =>
        new(new MemoryStream(new byte[] { 1, 2, 3 }), "receipt.jpg", "image/jpeg");

    [Theory]
    [InlineData(749, false)] // باقي 251 فوق 25%: مفتوح
    [InlineData(750, true)]  // باقي 250 عند 25% بالضبط: طابور
    [InlineData(751, true)]  // باقي 249 تحتها: طابور
    public async Task Queue_threshold_boundary(decimal collected, bool queueRequired)
    {
        var h = Build(collected: collected);
        var result = await h.Queue.Handle(Join(h, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(queueRequired, result.Status!.QueueRequired);
        Assert.Equal(queueRequired ? "active" : "open", result.Status.State);
        Assert.Equal(queueRequired ? 1 : 0, h.Entries.Count);
    }

    [Fact]
    public async Task One_active_only_and_waiting_sees_people_ahead_locked()
    {
        var h = Build();
        var results = new List<DonationQueueOutcome>();
        for (var i = 0; i < 6; i++)
        {
            h.Time.Now = h.Time.Now.AddSeconds(1);
            results.Add(await h.Queue.Handle(Join(h, Guid.NewGuid()), CancellationToken.None));
        }

        Assert.Equal("active", results[0].Status!.State);
        Assert.False(results[0].Status!.ControlsLocked);
        Assert.Equal(6, results[5].Status!.Position);
        Assert.Equal(5, results[5].Status!.PeopleAhead);
        Assert.Contains("في 5 قدامك", results[5].Status!.Message);
        Assert.True(results[5].Status!.ControlsLocked);
        Assert.Single(h.Entries, e => e.Status == DonationQueueEntryStatus.Active);
        Assert.Equal(3 * 60, results[0].Status!.TurnSecondsRemaining);
    }

    [Fact]
    public async Task Same_person_cannot_take_two_places_and_join_is_idempotent()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        var first = await h.Queue.Handle(Join(h, donor, "k1"), CancellationToken.None);
        var again = await h.Queue.Handle(Join(h, donor, "k2"), CancellationToken.None);
        var replay = await h.Queue.Handle(Join(h, donor, "k1"), CancellationToken.None);

        Assert.Equal(first.Status!.QueueEntryId, again.Status!.QueueEntryId);
        Assert.Equal(first.Status.QueueEntryId, replay.Status!.QueueEntryId);
        Assert.Single(h.Entries);
    }

    [Fact]
    public async Task Simultaneous_joins_only_one_becomes_active()
    {
        var h = Build();
        var joins = Enumerable.Range(0, 8)
            .Select(_ => h.Queue.Handle(Join(h, Guid.NewGuid()), CancellationToken.None))
            .ToArray();
        var results = await Task.WhenAll(joins);

        Assert.All(results, r => Assert.True(r.IsSuccess));
        Assert.Single(results, r => r.Status!.IsActive);
        Assert.Single(h.Entries, e => e.Status == DonationQueueEntryStatus.Active);
        Assert.Equal(8, h.Entries.Count(e => e.IsLive));
    }

    [Fact]
    public async Task Waiting_donor_cannot_donate_until_turn()
    {
        var h = Build();
        var active = Guid.NewGuid();
        var waiting = Guid.NewGuid();
        await h.Queue.Handle(Join(h, active), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(1);
        var waitingJoin = await h.Queue.Handle(Join(h, waiting), CancellationToken.None);

        var result = await h.Donate.Handle(new DonateCommand(
            waiting, 200m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: waitingJoin.Status!.QueueEntryId), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(DonationQueueConversion.NotYourTurnCode, result.Errors!);
        Assert.Empty(h.Donations);
    }

    [Fact]
    public async Task Active_donor_pays_partial_and_next_gets_turn()
    {
        var h = Build();
        var active = Guid.NewGuid();
        var next = Guid.NewGuid();
        var activeJoin = await h.Queue.Handle(Join(h, active), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(1);
        var nextJoin = await h.Queue.Handle(Join(h, next), CancellationToken.None);

        var result = await h.Donate.Handle(new DonateCommand(
            active, 100m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: activeJoin.Status!.QueueEntryId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("مؤقتة ومستنية تأكيد الحكيم", result.Message);
        Assert.Equal(DonationQueueEntryStatus.Completed, h.Entries[0].Status);
        Assert.Equal(DonationQueueEntryStatus.Active, h.Entries[1].Status);
        Assert.Contains(h.Broadcasts, b => b.Reason == "payment_completed"
            && b.RemainingAmount == 100m && !b.IsAwaitingConfirmation);

        var status = await h.Queue.Handle(new GetDonationQueueStatusQuery(
            h.Case.Id, next), CancellationToken.None);
        Assert.Equal("active", status.Status!.State);
        Assert.Equal(nextJoin.Status!.QueueEntryId, status.Status.QueueEntryId);
    }

    [Fact]
    public async Task Leaving_immediately_passes_turn_and_rejoin_goes_to_end()
    {
        var h = Build();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var joinA = await h.Queue.Handle(Join(h, a), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(1);
        await h.Queue.Handle(Join(h, b), CancellationToken.None);

        var left = await h.Queue.Handle(new LeaveDonationQueueCommand(
            h.Case.Id, joinA.Status!.QueueEntryId!.Value, a, null), CancellationToken.None);
        Assert.Equal("left", left.Status!.State);
        Assert.Equal(DonationQueueEntryStatus.Active, h.Entries[1].Status);

        h.Time.Now = h.Time.Now.AddSeconds(1);
        var rejoined = await h.Queue.Handle(Join(h, a), CancellationToken.None);
        Assert.Equal(2, rejoined.Status!.Position);
        Assert.Equal(1, rejoined.Status.PeopleAhead);
    }

    [Fact]
    public async Task Backend_expiry_passes_turn_without_heartbeat_and_no_extension()
    {
        var h = Build();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var joinA = await h.Queue.Handle(Join(h, a), CancellationToken.None);
        var expires = joinA.Status!.ExpiresAtUtc;
        h.Time.Now = h.Time.Now.AddSeconds(1);
        await h.Queue.Handle(Join(h, b), CancellationToken.None);

        // heartbeat ما بيمدّدش
        h.Time.Now = h.Time.Now.AddSeconds(60);
        var beat = await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, joinA.Status.QueueEntryId!.Value, a, null), CancellationToken.None);
        Assert.Equal(expires, beat.Status!.ExpiresAtUtc);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, h.Entries[1].Id, b, null), CancellationToken.None);

        // المستني بيبعت heartbeat دورياً عشان مكانه ما يبقاش stale،
        // وصاحب الدور اختفى فالباك بينقل الدور بعد انتهاء وقته
        h.Time.Now = h.Time.Now.AddSeconds(50);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, h.Entries[1].Id, b, null), CancellationToken.None);
        h.Time.Now = expires!.Value.AddSeconds(1);
        var bEntry = h.Entries[1];
        var beatB = await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, bEntry.Id, b, null), CancellationToken.None);

        Assert.Equal(DonationQueueEntryStatus.Expired, h.Entries[0].Status);
        Assert.Equal("active", beatB.Status!.State);
        Assert.Contains(h.Broadcasts, x => x.Reason == "turn_started");
    }

    [Fact]
    public async Task Get_status_after_expiry_returns_expired_not_bogus_waiting()
    {
        var h = Build();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var joinA = await h.Queue.Handle(Join(h, a), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(1);
        var joinB = await h.Queue.Handle(Join(h, b), CancellationToken.None);

        // ب مستني وبيبعت heartbeat، ووقت أ خلص فالدور راح لب
        h.Time.Now = h.Time.Now.AddSeconds(60);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, joinB.Status!.QueueEntryId!.Value, b, null), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(60);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, joinB.Status!.QueueEntryId!.Value, b, null), CancellationToken.None);
        h.Time.Now = joinA.Status!.ExpiresAtUtc!.Value.AddSeconds(1);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, joinB.Status!.QueueEntryId!.Value, b, null), CancellationToken.None);
        Assert.Equal(DonationQueueEntryStatus.Expired, h.Entries[0].Status);
        Assert.Equal(DonationQueueEntryStatus.Active, h.Entries[1].Status);

        // GET حالة أ بعد انتهاء مهلته: «منتهي» بحقولها، مش waiting
        // وهمية بصفر قدامه ورقمه ١ و«في متبرع بيكمل» معلقة.
        var status = await h.Queue.Handle(new GetDonationQueueStatusQuery(
            h.Case.Id, a), CancellationToken.None);
        Assert.True(status.IsSuccess);
        Assert.Equal("expired", status.Status!.State);
        Assert.Equal(joinA.Status.QueueEntryId, status.Status.QueueEntryId);
        Assert.Null(status.Status.Position);
        Assert.True(status.Status.HasActiveDonor);
        Assert.True(status.Status.CanRegisterAlreadyPaid);
        Assert.Equal(200m, status.Status.RemainingAmount);
        Assert.False(status.Status.IsCompleted);
        Assert.Contains("مهلة الدفع انتهت", status.Status.Message);

        // ب كمّل المتبقي كله: حالة أ تفضل «منتهي» والمتبقي صفر
        // واكتمال بالتعهدات باين، فبانر «أتممت الدفع بالفعل» يقول
        // الحالة اكتملت بحد تاني عن حق.
        var paidB = await h.Donate.Handle(new DonateCommand(
            b, 200m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: joinB.Status.QueueEntryId), CancellationToken.None);
        Assert.True(paidB.IsSuccess);
        var after = await h.Queue.Handle(new GetDonationQueueStatusQuery(
            h.Case.Id, a), CancellationToken.None);
        Assert.Equal("expired", after.Status!.State);
        Assert.Equal(0m, after.Status.RemainingAmount);
        Assert.True(after.Status.IsAwaitingConfirmation);
        Assert.True(after.Status.CanRegisterAlreadyPaid);
    }

    [Fact]
    public async Task Already_paid_after_timeout_registers_surplus_with_payment_code()
    {
        var h = Build();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var joinA = await h.Queue.Handle(Join(h, a), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(1);
        var joinB = await h.Queue.Handle(Join(h, b), CancellationToken.None);

        // ب مستني وبيبعت heartbeat، ووقت أ خلص فب دخل وتمم الدفع
        h.Time.Now = h.Time.Now.AddSeconds(60);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, joinB.Status!.QueueEntryId!.Value, b, null), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(60);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, joinB.Status!.QueueEntryId!.Value, b, null), CancellationToken.None);
        h.Time.Now = joinA.Status!.ExpiresAtUtc!.Value.AddSeconds(1);
        await h.Queue.Handle(new HeartbeatDonationQueueCommand(
            h.Case.Id, joinB.Status!.QueueEntryId!.Value, b, null), CancellationToken.None);
        var paidB = await h.Donate.Handle(new DonateCommand(
            b, 200m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: joinB.Status.QueueEntryId), CancellationToken.None);
        Assert.True(paidB.IsSuccess);

        // أ كان حوّل فعلاً: «أتممت الدفع بالفعل» بالإيصال
        var surplus = await h.Donate.Handle(new DonateCommand(
            a, 200m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: joinA.Status.QueueEntryId,
            AlreadyPaid: true), CancellationToken.None);

        Assert.True(surplus.IsSuccess);
        var donation = h.Donations.Single(d => d.IsSurplus);
        Assert.Null(donation.CaseId);
        Assert.Equal(h.Case.Id, donation.SurplusIntendedCaseId);
        Assert.Equal(DonationQueueConversion.SurplusTurnExpired, donation.SurplusReason);
        Assert.Contains("فلوسك ما راحتش", surplus.Message);
        Assert.Contains(donation.ReferenceCode!, surplus.Message);
        Assert.Contains("للاسترداد", surplus.Message);
        // ما اتخصمش من متبقي الحالة: التعهد الوحيد هو بتاع ب
        Assert.Equal(200m, h.Donations
            .Where(d => d.CaseId == h.Case.Id && d.Status == DonationStatus.Pending)
            .Sum(d => d.Amount ?? 0));
    }

    [Fact]
    public async Task Guest_joins_queue_and_pays_on_turn()
    {
        var h = Build();
        var deviceHash = GuestFingerprint.ComputeDevice("device-1");
        var join = await h.Queue.Handle(new JoinDonationQueueCommand(
            h.Case.Id, null, "fp", deviceHash), CancellationToken.None);
        Assert.Equal("active", join.Status!.State);

        var result = await h.Guest.Handle(new GuestDonateWithReceiptCommand(
            h.Case.Id, 200m, "fp", Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: join.Status.QueueEntryId,
            GuestDeviceHash: deviceHash), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Data!.IsSurplus);
        Assert.Equal(result.Data.ReferenceCode, result.Data.PaymentCode);
        Assert.True(result.Data.IsTemporaryPendingConfirmation);
        Assert.Equal(DonationQueueEntryStatus.Completed, h.Entries[0].Status);
    }

    [Fact]
    public async Task Guest_already_paid_surplus_has_code_and_options()
    {
        var h = Build();
        var active = Guid.NewGuid();
        await h.Queue.Handle(Join(h, active), CancellationToken.None);
        var deviceHash = GuestFingerprint.ComputeDevice("device-1");

        // المبلغ أكبر من المتبقي (٢٠٠): ما ينفعش على الحالة، فبيبقى
        // فائض بكود واختيارات. اللي ينفع على المتبقي بقى تعهد عادي.
        var result = await h.Guest.Handle(new GuestDonateWithReceiptCommand(
            h.Case.Id, 300m, "fp", Receipt(),
            TransferMethodId: h.Method.Id,
            AlreadyPaid: true,
            GuestDeviceHash: deviceHash), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Data!.IsSurplus);
        Assert.Equal(result.Data.ReferenceCode, result.Data.PaymentCode);
        Assert.Equal(DonationQueueConversion.SurplusOptions, result.Data.SurplusOptions);
        Assert.Contains("فلوسك ما راحتش", result.Message);
    }

    [Fact]
    public async Task Two_simultaneous_transfers_both_fit_open_case_both_become_pledges()
    {
        // سيناريو محمود ٢٠٢٦-١٢-١٦ بالأرقام: هدف ٦٠٠٠٠ ومستلم
        // ٥١١٨٠، فالمتبقي ٨٨٢٠ (أقل من ٢٥٪ والطابور شغال). اتنين
        // حوّلوا ١٠٠٠ و١٠٠٠ في نفس الوقت: اللي عليه الدور سجّل
        // عادي، والتاني كان مستني فسجّل «أتممت الدفع بالفعل»
        // بالإيصال. الاتنين مع بعض ما يقفلوش الحالة، فالاتنين
        // لازم يبقوا تعهدات عادية على الحالة، ولا واحد فائض.
        var h = Build(target: 60_000m, collected: 51_180m);
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var joinA = await h.Queue.Handle(Join(h, a), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(1);
        var joinB = await h.Queue.Handle(Join(h, b), CancellationToken.None);
        Assert.Equal("active", joinA.Status!.State);
        Assert.Equal("waiting", joinB.Status!.State);
        Assert.Equal(8_820m, joinB.Status.RemainingAmount);

        // ب حوّل فعلاً وهو مستني، وسجّل قبل ما أ يأكد دفعته
        var paidB = await h.Donate.Handle(new DonateCommand(
            b, 1_000m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: joinB.Status.QueueEntryId,
            AlreadyPaid: true), CancellationToken.None);
        Assert.True(paidB.IsSuccess);
        var confirmationB = Assert.IsType<
            Tawasol.Application.Common.Models.DonationConfirmationResult>(paidB);
        Assert.False(confirmationB.NeedsDonorChoice);
        Assert.False(confirmationB.IsSurplus);
        Assert.Equal(h.Case.Id, confirmationB.CaseId);

        // أ اللي عليه الدور أكد دفعته الألف بعده على طول
        var paidA = await h.Donate.Handle(new DonateCommand(
            a, 1_000m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: joinA.Status.QueueEntryId), CancellationToken.None);
        Assert.True(paidA.IsSuccess);
        var confirmationA = Assert.IsType<
            Tawasol.Application.Common.Models.DonationConfirmationResult>(paidA);
        Assert.False(confirmationA.NeedsDonorChoice);
        Assert.False(confirmationA.IsSurplus);

        // الاتنين تعهدات معلقة على الحالة، ومفيش أي فائض،
        // والمتبقي بقى ٦٨٢٠ والحالة لسه مفتوحة
        Assert.Equal(2, h.Donations.Count);
        Assert.DoesNotContain(h.Donations, d => d.IsSurplus);
        Assert.Equal(2_000m, h.Donations
            .Where(d => d.CaseId == h.Case.Id && d.Status == DonationStatus.Pending)
            .Sum(d => d.Amount ?? 0));
        Assert.Equal(6_820m, DonationQueueRules.Remaining(h.Case, 2_000m));
    }

    [Fact]
    public async Task Open_case_above_threshold_donates_without_queue()
    {
        var h = Build(collected: 0m);
        var result = await h.Donate.Handle(new DonateCommand(
            Guid.NewGuid(), 500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(h.Entries);
    }

    [Fact]
    public async Task Two_phones_cannot_both_cover_last_amount_second_gets_code_awaiting_choice()
    {
        // تجربة محمود: هدف ٢٠٠٠ ومستلم ١٠٠٠، فالمتبقي ٥٠٪ والطابور
        // مش شغال. تليفونين أكدوا ١٠٠٠ بإيصال في نفس اللحظة: واحد
        // بس يتعهد على الحالة، والتاني طلبه بيتسجل على المنصة بكود
        // مرجعي ثابت محتاج اختياره الصريح، مش بيترفض من غير كود
        // ولا بيتحول لصدقة عامة/حالة تانية بصمت.
        var h = Build(target: 2_000m, collected: 1_000m);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var results = await Task.WhenAll(
            h.Donate.Handle(new DonateCommand(
                first, 1_000m, h.Case.Id, null, Receipt: Receipt(),
                TransferMethodId: h.Method.Id), CancellationToken.None),
            h.Donate.Handle(new DonateCommand(
                second, 1_000m, h.Case.Id, null, Receipt: Receipt(),
                TransferMethodId: h.Method.Id), CancellationToken.None));

        Assert.All(results, r => Assert.True(r.IsSuccess));
        var confirmations = results
            .Select(r => Assert.IsType<
                Tawasol.Application.Common.Models.DonationConfirmationResult>(r))
            .ToList();
        var onCase = confirmations.Single(c => !c.NeedsDonorChoice);
        Assert.Equal("PendingHakimConfirmation", onCase.Outcome);
        Assert.Equal(h.Case.Id, onCase.CaseId);
        var awaiting = confirmations.Single(c => c.NeedsDonorChoice);
        Assert.Equal("AwaitingDonorChoice", awaiting.Outcome);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            awaiting.ReasonCode);
        Assert.Null(awaiting.CaseId);
        Assert.Equal(h.Case.Id, awaiting.SurplusIntendedCaseId);
        Assert.False(string.IsNullOrWhiteSpace(awaiting.ReferenceCode));
        Assert.Equal(2, h.Donations.Count);
        Assert.Equal(1_000m, h.Donations
            .Where(d => d.CaseId == h.Case.Id && d.Status == DonationStatus.Pending)
            .Sum(d => d.Amount ?? 0));
        var surplusDonation = h.Donations.Single(d => d.IsSurplus);
        Assert.Equal(awaiting.ReferenceCode, surplusDonation.ReferenceCode);
        Assert.Equal(SurplusResolutionStatus.PendingDecision,
            surplusDonation.SurplusResolution);
    }

    [Fact]
    public async Task Rejecting_closing_pledge_notifies_queue_audience_via_smart_engine()
    {
        var h = Build();
        var payer = Guid.NewGuid();
        var waiter = Guid.NewGuid();
        var joinPayer = await h.Queue.Handle(Join(h, payer), CancellationToken.None);
        h.Time.Now = h.Time.Now.AddSeconds(1);
        await h.Queue.Handle(Join(h, waiter), CancellationToken.None);
        var paid = await h.Donate.Handle(new DonateCommand(
            payer, 200m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id,
            QueueEntryId: joinPayer.Status!.QueueEntryId), CancellationToken.None);
        Assert.True(paid.IsSuccess);
        var pledge = h.Donations.Single();

        var waiterUser = new User("منتظر", "01000000000");
        // معرّف المستخدم من Identity: بنربطه بمعرّف المنتظر في الطابور
        waiterUser.Id = waiter;

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(waiter, It.IsAny<CancellationToken>()))
            .ReturnsAsync(waiterUser);
        users.Setup(r => r.GetByIdAsync(payer, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var notifications = new List<Notification>();
        var notificationRepo = new Mock<INotificationRepository>();
        notificationRepo.Setup(r => r.AddAsync(It.IsAny<Notification>(), It.IsAny<CancellationToken>()))
            .Callback((Notification n, CancellationToken _) => notifications.Add(n))
            .Returns(Task.CompletedTask);

        var contexts = new List<NotificationEventContext>();
        var smart = new Mock<ISmartNotificationService>();
        smart.Setup(s => s.NotifyAsync(It.IsAny<Notification>(), It.IsAny<string?>(),
                It.IsAny<NotificationEventContext>(), It.IsAny<CancellationToken>()))
            .Callback((Notification _, string? _, NotificationEventContext c, CancellationToken _) =>
                contexts.Add(c))
            .ReturnsAsync(new Tawasol.Application.Features.Notifications.Decision.NotificationDecision(
                Tawasol.Application.Features.Notifications.Decision.NotificationDecisionOutcome.SavedOnly,
                "test", null, "case_reopened"));

        h.DonationRepo.Setup(r => r.GetByIdForUpdateAsync(pledge.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pledge);
        // استعلام الداتابيز قبل الحفظ لسه شايف التعهد معلّقاً
        h.DonationRepo.Setup(r => r.SumPendingByCaseAsync(h.Case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(200m);

        var reject = new RejectDonationCommandHandler(
            h.DonationRepo.Object, h.Cases.Object, users.Object,
            notificationRepo.Object, smart.Object, new SerializingUnitOfWork(),
            h.Updates.Object, null, h.QueueRepo.Object);

        var result = await reject.Handle(
            new RejectDonationCommand(pledge.Id, "إيصال غير واضح"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var reopened = Assert.Single(notifications);
        Assert.Equal(waiter, reopened.UserId);
        Assert.Contains("اتفتحت تاني", reopened.Message);
        var context = Assert.Single(contexts);
        Assert.Equal(PushNotificationData.CaseReopened, context.Type);
        Assert.True(context.IsExplicitFollower);
        Assert.Contains(h.Broadcasts, b => b.Reason == "case_reopened" && b.RemainingAmount == 200m);
        // المنتظر خد دوره بعد إعادة الفتح
        Assert.Equal(DonationQueueEntryStatus.Active,
            h.Entries.Single(e => e.DonorId == waiter).Status);
    }
}
