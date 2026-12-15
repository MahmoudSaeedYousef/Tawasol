using Moq;
using Tawasol.Application.Features.Donations.Commands.AcceptPledge;
using Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;
using Tawasol.Application.Features.Donations.Commands.RejectPledge;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// سباقات كمية المسار العيني (ملاحظة التدقيق 3): القفل نفسه على SQL Server
// (UPDLOCK على صف البند ثم التعهد)، والاختبارات دي بتثبت منطق الفحص اللي
// بيشتغل جوه القفل: تعهد تاني يتجاوز المتاح يترفض، والرفض/الإلغاء بيحرر
// الكمية، والقبول المزدوج ما يحجزش مرتين.
public class InKindPledgeQuantityRaceTests
{
    private sealed class World
    {
        public Case Case { get; }
        public CaseItem Item { get; }
        public List<InKindDonation> Pledges { get; } = new();
        public Mock<ICaseItemRepository> Items { get; } = new();
        public Mock<IInKindDonationRepository> InKind { get; } = new();
        public Mock<ICaseRepository> Cases { get; } = new();
        public Mock<IUnitOfWork> Uow { get; } = new();

        public World(int target = 5)
        {
            Case = new Case("حالة", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid());
            Case.TransitionTo(CaseStatus.Researched);
            Case.TransitionTo(CaseStatus.Published);
            Case.AddItem("بطانية", "بطانية شتوية", CaseItemType.PhysicalItem, target);
            Item = Case.Items.First();

            Cases.Setup(r => r.GetByIdAsync(Case.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Case);
            Items.Setup(r => r.GetByIdForUpdateAsync(Item.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Item);
            Items.Setup(r => r.GetByIdAsync(Item.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Item);
            InKind.Setup(r => r.GetByCaseItemIdAsync(Item.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Pledges.ToList());
            InKind.Setup(r => r.AddAsync(It.IsAny<InKindDonation>(), It.IsAny<CancellationToken>()))
                .Callback<InKindDonation, CancellationToken>((d, _) => Pledges.Add(d))
                .Returns(Task.CompletedTask);
            InKind.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, CancellationToken _) => Pledges.FirstOrDefault(p => p.Id == id));
            InKind.Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, CancellationToken _) => Pledges.FirstOrDefault(p => p.Id == id));
            InKind.Setup(r => r.Update(It.IsAny<InKindDonation>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        public PledgeInKindDonationCommandHandler CreateHandler() => new(
            Cases.Object, Items.Object, InKind.Object,
            Mock.Of<IDonationRepository>(), Mock.Of<IUserRepository>(),
            Uow.Object, Mock.Of<ICaseUpdateService>());

        public AcceptPledgeCommandHandler AcceptHandler() => new(
            InKind.Object, Items.Object, Cases.Object, Mock.Of<IUserRepository>(),
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(),
            Uow.Object, Mock.Of<ICaseUpdateService>());

        public RejectPledgeCommandHandler RejectHandler() => new(
            InKind.Object, Items.Object, Cases.Object, Mock.Of<IUserRepository>(),
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(),
            Uow.Object, Mock.Of<ICaseUpdateService>());

        public CancelPledgeInKindDonationCommandHandler CancelHandler() => new(
            Cases.Object, Items.Object, InKind.Object,
            Uow.Object, Mock.Of<ICaseUpdateService>());

        public Task<Tawasol.Application.Common.Models.Result<Guid>> Pledge(int quantity, Guid? donor = null) =>
            CreateHandler().Handle(
                new PledgeInKindDonationCommand(donor ?? Guid.NewGuid(), Case.Id, Item.Id, quantity, ItemCondition.New, null),
                CancellationToken.None);
    }

    [Fact]
    public async Task Second_pledge_over_the_available_quantity_is_refused()
    {
        var world = new World(target: 5);

        var first = await world.Pledge(4);
        var second = await world.Pledge(2);

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Contains("أكبر من الكمية المتاحة للتعهد (1)", second.Errors!.Single());
        Assert.Single(world.Pledges);
        // الفحص حصل على قراءة مقفولة للبند، مش قراءة عادية
        world.Items.Verify(r => r.GetByIdForUpdateAsync(world.Item.Id, It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task Rejecting_a_pending_pledge_frees_its_quantity()
    {
        var world = new World(target: 5);
        var first = await world.Pledge(5);
        Assert.True(first.IsSuccess);
        Assert.False((await world.Pledge(1)).IsSuccess);

        var rejected = await world.RejectHandler().Handle(
            new RejectPledgeCommand(first.Data), CancellationToken.None);
        Assert.True(rejected.IsSuccess);

        var after = await world.Pledge(5);
        Assert.True(after.IsSuccess);
    }

    [Fact]
    public async Task Cancelling_a_verified_pledge_frees_the_reserved_quantity_once()
    {
        var world = new World(target: 5);
        var donor = Guid.NewGuid();
        var created = await world.Pledge(5, donor);
        Assert.True(created.IsSuccess);

        var accepted = await world.AcceptHandler().Handle(
            new AcceptPledgeCommand(created.Data), CancellationToken.None);
        Assert.True(accepted.IsSuccess);
        Assert.Equal(0, world.Item.RemainingAmount);

        var cancel = new CancelPledgeInKindDonationCommand(
            created.Data, world.Case.Id, world.Item.Id, 5, donor);
        var cancelled = await world.CancelHandler().Handle(cancel, CancellationToken.None);
        Assert.True(cancelled.IsSuccess);
        Assert.Equal(5, world.Item.RemainingAmount);

        // إلغاء تاني ما يحررش الكمية مرة تانية
        var again = await world.CancelHandler().Handle(cancel, CancellationToken.None);
        Assert.False(again.IsSuccess);
        Assert.Equal(5, world.Item.RemainingAmount);

        Assert.True((await world.Pledge(5)).IsSuccess);
    }

    [Fact]
    public async Task Accepting_the_same_pledge_twice_reserves_the_quantity_once()
    {
        var world = new World(target: 5);
        var created = await world.Pledge(3);
        Assert.True(created.IsSuccess);

        var first = await world.AcceptHandler().Handle(
            new AcceptPledgeCommand(created.Data), CancellationToken.None);
        var second = await world.AcceptHandler().Handle(
            new AcceptPledgeCommand(created.Data), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Equal(3, world.Item.PledgedAmount);
    }

    [Fact]
    public async Task Accepting_over_the_remaining_quantity_is_refused()
    {
        var world = new World(target: 5);
        // تعهدان معلّقان اتعملوا قبل قاعدة المتاح (بيانات قديمة): 4 + 4 على بند 5
        var a = new InKindDonation(Guid.NewGuid(), world.Item.Id, ItemCondition.New, 4);
        var b = new InKindDonation(Guid.NewGuid(), world.Item.Id, ItemCondition.New, 4);
        world.Pledges.AddRange(new[] { a, b });

        Assert.True((await world.AcceptHandler().Handle(
            new AcceptPledgeCommand(a.Id), CancellationToken.None)).IsSuccess);

        var second = await world.AcceptHandler().Handle(
            new AcceptPledgeCommand(b.Id), CancellationToken.None);
        Assert.False(second.IsSuccess);
        Assert.Equal(4, world.Item.PledgedAmount);
        Assert.Equal(DonationStatus.Pending, b.Status);
    }
}
