using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Features.Donations.Holds;
using Tawasol.Application.Features.Donations.Queries.GetPendingDonations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// حجز مبلغ التبرع المؤقت ومسار الفائض.
// ملحوظة صدق: اختبار السباق هنا بيحاكي تسلسل قفل صف الحالة بـsemaphore
// في وحدة العمل الوهمية، وبيثبت منطق «واحد بس يكسب». قفل SQL الحقيقي
// (UPDLOCK, ROWLOCK في GetByIdForUpdateAsync) مش بيشتغل في CI لأنه
// مفيش SQL Server في الاختبارات، وده نفس حد اختبارات التعهد القائمة.
public class DonationHoldTests
{
    private sealed class FakeTimeProvider(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    // وحدة عمل بتحاكي قفل صف الحالة: ترانزاكشن واحدة في المرة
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
        public required List<DonationHold> Holds { get; init; }
        public required List<Donation> Donations { get; init; }
        public required List<DonationPresenceDto> Broadcasts { get; init; }
        public required FakeTimeProvider Time { get; init; }
        public required DonationHoldCommandHandler HoldHandler { get; init; }
        public required DonateCommandHandler DonateHandler { get; init; }
        public required GuestDonateCommandHandler GuestHandler { get; init; }
        public required Mock<ICaseRepository> Cases { get; init; }
        public required Mock<IDonationRepository> DonationRepo { get; init; }
        public required Mock<IUserRepository> Users { get; init; }
    }

    private static Harness Build(decimal target = 1_000m, decimal collected = 0m, bool fulfilled = false)
    {
        var @case = new Case("عملية", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        @case.CollectedAmount = collected;
        if (fulfilled)
            @case.TransitionTo(CaseStatus.Fulfilled);

        var method = new TransferMethod("InstaPay", "user@example", null, 1);
        var holds = new List<DonationHold>();
        var donations = new List<Donation>();
        var broadcasts = new List<DonationPresenceDto>();
        var time = new FakeTimeProvider(DateTime.UtcNow);
        var unitOfWork = new SerializingUnitOfWork();
        var options = Options.Create(new DonationOptions());

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(async (Guid id, CancellationToken _) =>
            {
                // تأخير صغير جوه الترانزاكشن عشان سباق الاختبار يبقى حقيقي
                await Task.Delay(20);
                return id == @case.Id ? @case : null;
            });
        cases.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == @case.Id ? @case : null);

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
        donationRepo.Setup(r => r.GetByStatusAsync(It.IsAny<DonationStatus>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DonationStatus status, CancellationToken _) =>
                donations.Where(d => d.Status == status).ToList());

        var holdRepo = new Mock<IDonationHoldRepository>();
        holdRepo.Setup(r => r.AddAsync(It.IsAny<DonationHold>(), It.IsAny<CancellationToken>()))
            .Callback((DonationHold h, CancellationToken _) => { lock (holds) holds.Add(h); })
            .Returns(Task.CompletedTask);
        holdRepo.Setup(r => r.ListActiveByCaseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
            {
                lock (holds)
                    return holds.Where(h => h.CaseId == id && h.Status == DonationHoldStatus.Active).ToList();
            });
        holdRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => holds.FirstOrDefault(h => h.Id == id));
        holdRepo.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) =>
                holds.FirstOrDefault(h => h.IdempotencyKey == key));

        var transferRepo = new Mock<ITransferMethodRepository>();
        transferRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == method.Id ? method : null);

        var updates = new Mock<ICaseUpdateService>();
        updates.Setup(s => s.NotifyDonationPresenceChangedAsync(It.IsAny<DonationPresenceDto>()))
            .Callback((DonationPresenceDto p) => broadcasts.Add(p))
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

        var users = new Mock<IUserRepository>();

        return new Harness
        {
            Case = @case,
            Method = method,
            Holds = holds,
            Donations = donations,
            Broadcasts = broadcasts,
            Time = time,
            Cases = cases,
            DonationRepo = donationRepo,
            Users = users,
            HoldHandler = new DonationHoldCommandHandler(
                cases.Object, donationRepo.Object, holdRepo.Object, transferRepo.Object,
                unitOfWork, updates.Object, options, time),
            DonateHandler = new DonateCommandHandler(
                donationRepo.Object, cases.Object, unitOfWork, files.Object,
                updates.Object, options, null, transferRepo.Object, holdRepo.Object),
            GuestHandler = new GuestDonateCommandHandler(
                cases.Object, donationRepo.Object, files.Object, unitOfWork,
                updates.Object, options, accessor.Object, null, transferRepo.Object, holdRepo.Object)
        };
    }

    private static CreateDonationHoldCommand HoldFor(
        Harness h, Guid donorId, decimal amount, string? key = null) =>
        new(h.Case.Id, amount, h.Method.Id, donorId, null, null, false, key);

    private static FileModel Receipt() =>
        new(new MemoryStream(new byte[] { 1, 2, 3 }), "receipt.jpg", "image/jpeg");

    [Fact]
    public async Task A_full_hold_blocks_everyone_else()
    {
        var h = Build();
        var first = await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None);
        var second = await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1m), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.Equal(0m, first.Hold!.AvailableAmount);
        Assert.Equal(1, first.Hold.ActiveDonorsCount);
        Assert.False(second.IsSuccess);
        Assert.Equal(DonationHoldCommandHandler.AmountExceedsAvailable, second.Code);
        Assert.Equal(0m, second.Presence!.AvailableAmount);
        Assert.Single(h.Holds);
        Assert.Contains(h.Broadcasts, p => p.HeldAmount == 1_000m && p.ActiveDonorsCount == 1);
    }

    [Fact]
    public async Task A_partial_hold_leaves_the_rest_available()
    {
        var h = Build(target: 1_000m, collected: 200m);
        var a = await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 300m), CancellationToken.None);
        var b = await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 500m), CancellationToken.None);
        var presence = await h.HoldHandler.Handle(
            new GetDonationPresenceQuery(h.Case.Id), CancellationToken.None);

        Assert.True(a.IsSuccess);
        Assert.Equal(800m, a.Hold!.RemainingAmount);
        Assert.Equal(500m, a.Hold.AvailableAmount);
        Assert.True(b.IsSuccess);
        Assert.Equal(0m, b.Hold!.AvailableAmount);
        Assert.Equal(2, presence.Presence!.ActiveDonorsCount);
        Assert.Equal(800m, presence.Presence.HeldAmount);
    }

    [Fact]
    public async Task Two_donors_racing_for_the_last_amount_only_one_wins()
    {
        var h = Build();
        var results = await Task.WhenAll(
            h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None),
            h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None));

        Assert.Equal(1, results.Count(r => r.IsSuccess));
        Assert.Equal(1, results.Count(r => !r.IsSuccess
            && r.Code == DonationHoldCommandHandler.AmountExceedsAvailable));
        Assert.Single(h.Holds);
    }

    [Fact]
    public async Task The_same_donor_amends_their_hold_instead_of_holding_twice()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        var first = await h.HoldHandler.Handle(HoldFor(h, donor, 400m), CancellationToken.None);
        var amended = await h.HoldHandler.Handle(HoldFor(h, donor, 700m), CancellationToken.None);
        var same = await h.HoldHandler.Handle(HoldFor(h, donor, 700m), CancellationToken.None);

        Assert.True(amended.IsSuccess);
        Assert.Equal(first.Hold!.HoldId, amended.Hold!.HoldId);
        Assert.Equal(700m, amended.Hold.Amount);
        Assert.Equal(300m, amended.Hold.AvailableAmount);
        Assert.Equal(first.Hold.HoldId, same.Hold!.HoldId);
        Assert.Single(h.Holds);
    }

    [Fact]
    public async Task Idempotency_replay_returns_the_same_hold()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        var first = await h.HoldHandler.Handle(HoldFor(h, donor, 500m, "attempt-1"), CancellationToken.None);
        var replay = await h.HoldHandler.Handle(HoldFor(h, donor, 500m, "attempt-1"), CancellationToken.None);
        var reused = await h.HoldHandler.Handle(HoldFor(h, donor, 600m, "attempt-1"), CancellationToken.None);

        Assert.Equal(first.Hold!.HoldId, replay.Hold!.HoldId);
        Assert.Single(h.Holds);
        Assert.False(reused.IsSuccess);
        Assert.Equal(DonationHoldCommandHandler.IdempotencyKeyReused, reused.Code);
    }

    [Fact]
    public async Task A_guest_hold_needs_a_device_id_and_works_with_one()
    {
        var h = Build();
        var withoutDevice = await h.HoldHandler.Handle(
            new CreateDonationHoldCommand(h.Case.Id, 500m, h.Method.Id, null, "fp", null),
            CancellationToken.None);
        var deviceHash = GuestFingerprint.ComputeDevice("device-1");
        var withDevice = await h.HoldHandler.Handle(
            new CreateDonationHoldCommand(h.Case.Id, 500m, h.Method.Id, null, "fp", deviceHash),
            CancellationToken.None);
        var strangerCancel = await h.HoldHandler.Handle(
            new CancelDonationHoldCommand(h.Case.Id, withDevice.Hold!.HoldId, null,
                GuestFingerprint.ComputeDevice("device-2")),
            CancellationToken.None);

        Assert.False(withoutDevice.IsSuccess);
        Assert.Equal(DonationHoldCommandHandler.GuestDeviceRequired, withoutDevice.Code);
        Assert.True(withDevice.IsSuccess);
        Assert.False(strangerCancel.IsSuccess);
        Assert.Equal(DonationHoldCommandHandler.HoldForbidden, strangerCancel.Code);
    }

    [Fact]
    public async Task Heartbeat_extends_at_most_twice_and_only_when_needed()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        var created = await h.HoldHandler.Handle(HoldFor(h, donor, 1_000m), CancellationToken.None);
        var holdId = created.Hold!.HoldId;
        var start = h.Time.Now;

        // نبضة بدري: مفيش تمديد يتحرق
        h.Time.Now = start.AddMinutes(1);
        var early = await h.HoldHandler.Handle(
            new HeartbeatDonationHoldCommand(h.Case.Id, holdId, donor, null), CancellationToken.None);
        Assert.Equal(0, early.Hold!.ExtensionsUsed);
        Assert.Equal(created.Hold.ExpiresAtUtc, early.Hold.ExpiresAtUtc);

        h.Time.Now = start.AddMinutes(4.5);
        var first = await h.HoldHandler.Handle(
            new HeartbeatDonationHoldCommand(h.Case.Id, holdId, donor, null), CancellationToken.None);
        Assert.Equal(1, first.Hold!.ExtensionsUsed);
        Assert.Equal(start.AddMinutes(9.5), first.Hold.ExpiresAtUtc);

        h.Time.Now = start.AddMinutes(9);
        var second = await h.HoldHandler.Handle(
            new HeartbeatDonationHoldCommand(h.Case.Id, holdId, donor, null), CancellationToken.None);
        Assert.Equal(2, second.Hold!.ExtensionsUsed);
        Assert.Equal(2, second.Hold.MaxExtensions);

        h.Time.Now = start.AddMinutes(13.5);
        var third = await h.HoldHandler.Handle(
            new HeartbeatDonationHoldCommand(h.Case.Id, holdId, donor, null), CancellationToken.None);
        Assert.True(third.IsSuccess);
        Assert.Equal(2, third.Hold!.ExtensionsUsed);
        Assert.Equal(second.Hold.ExpiresAtUtc, third.Hold.ExpiresAtUtc);
        Assert.True(third.Hold.ExpiresAtUtc <= start.AddMinutes(15));
    }

    [Fact]
    public async Task An_expired_hold_frees_the_amount_and_broadcasts_presence()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        var created = await h.HoldHandler.Handle(HoldFor(h, donor, 1_000m), CancellationToken.None);

        h.Time.Now = h.Time.Now.AddMinutes(6);
        var presence = await h.HoldHandler.Handle(
            new GetDonationPresenceQuery(h.Case.Id), CancellationToken.None);
        var heartbeat = await h.HoldHandler.Handle(
            new HeartbeatDonationHoldCommand(h.Case.Id, created.Hold!.HoldId, donor, null),
            CancellationToken.None);

        Assert.Equal(1_000m, presence.Presence!.AvailableAmount);
        Assert.Equal(0, presence.Presence.ActiveDonorsCount);
        Assert.Equal(DonationHoldStatus.Expired, h.Holds.Single().Status);
        Assert.Contains(h.Broadcasts, p => p.AvailableAmount == 1_000m && p.ActiveDonorsCount == 0);
        Assert.False(heartbeat.IsSuccess);
        Assert.Equal(DonationHoldCommandHandler.HoldExpired, heartbeat.Code);
    }

    [Fact]
    public async Task Cancelling_a_hold_frees_the_amount_immediately()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        var created = await h.HoldHandler.Handle(HoldFor(h, donor, 1_000m), CancellationToken.None);
        var cancelled = await h.HoldHandler.Handle(
            new CancelDonationHoldCommand(h.Case.Id, created.Hold!.HoldId, donor, null),
            CancellationToken.None);
        var next = await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None);

        Assert.True(cancelled.IsSuccess);
        Assert.Equal(1_000m, cancelled.Presence!.AvailableAmount);
        Assert.True(next.IsSuccess);
    }

    [Fact]
    public async Task A_valid_hold_converts_to_a_pending_pledge_without_double_counting()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        var created = await h.HoldHandler.Handle(HoldFor(h, donor, 1_000m), CancellationToken.None);

        var result = await h.DonateHandler.Handle(
            new DonateCommand(donor, 1_000m, h.Case.Id, null,
                Receipt: Receipt(), HoldId: created.Hold!.HoldId),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(h.Donations);
        Assert.Equal(h.Case.Id, donation.CaseId);
        Assert.False(donation.IsSurplus);
        // قناة الحجز اتورثت من غير ما الموبايل يبعتها تاني
        Assert.Equal(h.Method.Id, donation.TransferMethodId);
        Assert.Equal(1_000m, h.Case.PledgedAmount);
        Assert.Equal(DonationHoldStatus.Converted, h.Holds.Single().Status);
        Assert.Equal(donation.Id, h.Holds.Single().ConvertedDonationId);
        var last = h.Broadcasts.Last();
        Assert.Equal(0m, last.RemainingAmount);
        Assert.Equal(0m, last.HeldAmount);
        Assert.Equal(0m, last.AvailableAmount);
    }

    [Fact]
    public async Task A_direct_donation_cannot_jump_over_someone_elses_hold()
    {
        var h = Build();
        await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None);

        var result = await h.DonateHandler.Handle(
            new DonateCommand(Guid.NewGuid(), 1_000m, h.Case.Id, null),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Empty(h.Donations);
        Assert.Equal(0m, h.Case.PledgedAmount);
    }

    [Fact]
    public async Task A_transferred_amount_with_receipt_becomes_surplus_instead_of_being_lost()
    {
        var h = Build();
        await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None);

        var result = await h.DonateHandler.Handle(
            new DonateCommand(Guid.NewGuid(), 1_000m, h.Case.Id, null, Receipt: Receipt()),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("قرار الحكيم", result.Message);
        var donation = Assert.Single(h.Donations);
        Assert.True(donation.IsSurplus);
        Assert.Null(donation.CaseId);
        Assert.Equal(h.Case.Id, donation.SurplusIntendedCaseId);
        Assert.Equal("AMOUNT_EXCEEDS_AVAILABLE", donation.SurplusReason);
        Assert.NotNull(donation.ReceiptUrl);
        // الفائض ما دخلش في متبقي/متعهد الحالة
        Assert.Equal(0m, h.Case.PledgedAmount);
        // ومفيش انتهاء تلقائي يرفض فلوس اتحوّلت فعلاً
        donation.StartConfirmationWindow(DateTime.UtcNow.AddHours(-100));
        Assert.Equal(DonationReminderAction.None,
            donation.NextReminderAction(DateTime.UtcNow));
    }

    [Fact]
    public async Task An_expired_hold_with_receipt_becomes_surplus_with_the_right_reason()
    {
        var h = Build();
        var donor = Guid.NewGuid();
        h.Time.Now = DateTime.UtcNow.AddMinutes(-10);
        var stale = await h.HoldHandler.Handle(HoldFor(h, donor, 1_000m), CancellationToken.None);
        h.Time.Now = DateTime.UtcNow;
        var winner = await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None);
        Assert.True(winner.IsSuccess);

        var result = await h.DonateHandler.Handle(
            new DonateCommand(donor, 1_000m, h.Case.Id, null,
                Receipt: Receipt(), HoldId: stale.Hold!.HoldId),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(h.Donations);
        Assert.True(donation.IsSurplus);
        Assert.Equal("HOLD_EXPIRED", donation.SurplusReason);
    }

    [Fact]
    public async Task A_guest_hold_converts_and_a_guest_surplus_is_saved()
    {
        var h = Build();
        var deviceHash = GuestFingerprint.ComputeDevice("device-1");
        var created = await h.HoldHandler.Handle(
            new CreateDonationHoldCommand(h.Case.Id, 600m, h.Method.Id, null, "fp", deviceHash),
            CancellationToken.None);

        var converted = await h.GuestHandler.Handle(
            new GuestDonateWithReceiptCommand(h.Case.Id, 600m, "fp", Receipt(),
                HoldId: created.Hold!.HoldId),
            CancellationToken.None);

        Assert.True(converted.IsSuccess);
        Assert.False(converted.Data!.IsSurplus);
        Assert.Equal(DonationHoldStatus.Converted, h.Holds.Single().Status);
        Assert.Equal(600m, h.Case.PledgedAmount);

        // ضيف تاني حوّل الباقي وزيادة ورفع إيصال: فائض مش رفض
        var surplus = await h.GuestHandler.Handle(
            new GuestDonateWithReceiptCommand(h.Case.Id, 500m, "fp2", Receipt()),
            CancellationToken.None);

        Assert.True(surplus.IsSuccess);
        Assert.True(surplus.Data!.IsSurplus);
        Assert.Equal(2, h.Donations.Count);
        Assert.True(h.Donations.Last().IsSurplus);
        Assert.Equal(600m, h.Case.PledgedAmount);
    }

    [Fact]
    public async Task A_guest_receipt_on_a_fulfilled_case_becomes_surplus()
    {
        var h = Build(target: 1_000m, collected: 1_000m, fulfilled: true);

        var result = await h.GuestHandler.Handle(
            new GuestDonateWithReceiptCommand(h.Case.Id, 500m, "fp", Receipt()),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Data!.IsSurplus);
        Assert.Equal("CASE_COMPLETED", h.Donations.Single().SurplusReason);
    }

    [Fact]
    public async Task Surplus_is_flagged_for_the_hakim_in_the_pending_list()
    {
        var h = Build();
        await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_000m), CancellationToken.None);
        await h.DonateHandler.Handle(
            new DonateCommand(Guid.NewGuid(), 1_000m, h.Case.Id, null, Receipt: Receipt()),
            CancellationToken.None);

        var pending = new GetPendingDonationsQueryHandler(
            h.DonationRepo.Object, h.Cases.Object, h.Users.Object);
        var result = await pending.Handle(new GetPendingDonationsQuery(), CancellationToken.None);

        var dto = Assert.Single(result.Data!);
        Assert.True(dto.IsSurplus);
        Assert.Equal(h.Case.Id, dto.SurplusIntendedCaseId);
        Assert.Equal(h.Case.Title, dto.SurplusIntendedCaseTitle);
        Assert.Null(dto.CaseId);
        Assert.NotNull(dto.ReceiptUrl);
    }

    [Fact]
    public async Task A_hold_needs_a_transfer_method_and_an_available_amount()
    {
        var h = Build();
        var noMethod = await h.HoldHandler.Handle(
            new CreateDonationHoldCommand(h.Case.Id, 500m, null, Guid.NewGuid(), null, null),
            CancellationToken.None);
        var tooMuch = await h.HoldHandler.Handle(HoldFor(h, Guid.NewGuid(), 1_001m), CancellationToken.None);

        Assert.False(noMethod.IsSuccess);
        Assert.Equal(DonationHoldCommandHandler.TransferMethodRequired, noMethod.Code);
        Assert.False(tooMuch.IsSuccess);
        Assert.Equal(DonationHoldCommandHandler.AmountExceedsAvailable, tooMuch.Code);
        Assert.Empty(h.Holds);
    }
}
