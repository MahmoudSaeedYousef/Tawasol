using AutoMapper;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// منع تكرار الإنشاء: نفس مفتاح العميل مرتين = سجل واحد ونفس الرد،
// ومفتاحين مختلفين = سجلين. من غير مفتاح السلوك القديم زي ما هو.
public class IdempotencyTests
{

    // قناة دفع مفعّلة إجبارية في كل تبرع مالي
    private static readonly TransferMethod Channel = new(
        TransferMethodKinds.VodafoneCash, "01000000000", "اسم تجريبي", 1);

    private static ITransferMethodRepository ChannelRepository()
    {
        var repository = new Mock<ITransferMethodRepository>();
        repository
            .Setup(r => r.GetByIdAsync(Channel.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Channel);
        return repository.Object;
    }

    private static Case PublishedCase()
    {
        var @case = new Case("حالة", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Fact]
    public async Task Donate_same_key_twice_creates_one_record()
    {
        var @case = PublishedCase();
        var store = new List<Donation>();
        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Callback<Donation, CancellationToken>((d, _) => store.Add(d)).Returns(Task.CompletedTask);
        donations.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string k, CancellationToken _) => store.FirstOrDefault(d => d.IdempotencyKey == k));
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => @case.PledgedAmount);
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);
        var handler = new DonateCommandHandler(donations.Object, cases.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<IFileService>(), Mock.Of<ICaseUpdateService>(), Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            transferMethodRepository: ChannelRepository());
        var donor = Guid.NewGuid();
        DonateCommand Cmd(string key) => new(donor, 100m, @case.Id, null, IdempotencyKey: key, TransferMethodId: Channel.Id);

        var first = await handler.Handle(Cmd("k1"), CancellationToken.None);
        var retry = await handler.Handle(Cmd("k1"), CancellationToken.None);
        var other = await handler.Handle(Cmd("k2"), CancellationToken.None);

        Assert.True(first.IsSuccess && retry.IsSuccess && other.IsSuccess);
        Assert.Equal(first.Data, retry.Data);
        Assert.NotEqual(first.Data, other.Data);
        Assert.Equal(2, store.Count);
        Assert.Equal(200m, @case.PledgedAmount);
    }

    [Fact]
    public async Task Guest_same_key_twice_creates_one_record()
    {
        var store = new List<Donation>();
        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Callback<Donation, CancellationToken>((d, _) => store.Add(d)).Returns(Task.CompletedTask);
        donations.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string k, CancellationToken _) => store.FirstOrDefault(d => d.IdempotencyKey == k));
        donations.Setup(r => r.ReferenceCodeExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var handler = new GuestDonateCommandHandler(Mock.Of<ICaseRepository>(), donations.Object,
            Mock.Of<IFileService>(), Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>(),
            Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            transferMethodRepository: ChannelRepository());

        var first = await handler.Handle(new GuestDonateCommand(Guid.Empty, 100m, "fp", "k1", TransferMethodId: Channel.Id), CancellationToken.None);
        var retry = await handler.Handle(new GuestDonateCommand(Guid.Empty, 100m, "fp", "k1", TransferMethodId: Channel.Id), CancellationToken.None);
        var other = await handler.Handle(new GuestDonateCommand(Guid.Empty, 100m, "fp", "k2", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.True(first.IsSuccess && retry.IsSuccess && other.IsSuccess);
        Assert.Equal(first.Data!.Id, retry.Data!.Id);
        Assert.Equal(first.Data.ReferenceCode, retry.Data.ReferenceCode);
        Assert.NotEqual(first.Data.Id, other.Data!.Id);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public async Task Pledge_same_key_twice_creates_one_record()
    {
        var @case = PublishedCase();
        @case.AddItem("بطانية", "بطانية", CaseItemType.PhysicalItem, 5);
        var item = @case.Items.First();
        var store = new List<InKindDonation>();
        var inKind = new Mock<IInKindDonationRepository>();
        inKind.Setup(r => r.AddAsync(It.IsAny<InKindDonation>(), It.IsAny<CancellationToken>()))
            .Callback<InKindDonation, CancellationToken>((d, _) => store.Add(d)).Returns(Task.CompletedTask);
        inKind.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string k, CancellationToken _) => store.FirstOrDefault(d => d.IdempotencyKey == k));
        inKind.Setup(r => r.GetByCaseItemIdAsync(item.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => store.ToList());
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);
        var items = new Mock<ICaseItemRepository>();
        items.Setup(r => r.GetByIdForUpdateAsync(item.Id, It.IsAny<CancellationToken>())).ReturnsAsync(item);
        var handler = new PledgeInKindDonationCommandHandler(cases.Object, items.Object, inKind.Object,
            Mock.Of<IDonationRepository>(), Mock.Of<IUserRepository>(), Mock.Of<IUnitOfWork>(),
            Mock.Of<ICaseUpdateService>());
        var donor = Guid.NewGuid();
        PledgeInKindDonationCommand Cmd(string key) =>
            new(donor, @case.Id, item.Id, 1, ItemCondition.New, null, false, key);

        var first = await handler.Handle(Cmd("k1"), CancellationToken.None);
        var retry = await handler.Handle(Cmd("k1"), CancellationToken.None);
        var other = await handler.Handle(Cmd("k2"), CancellationToken.None);

        Assert.True(first.IsSuccess && retry.IsSuccess && other.IsSuccess);
        Assert.Equal(first.Data, retry.Data);
        Assert.NotEqual(first.Data, other.Data);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public async Task CreateCase_same_key_twice_creates_one_record()
    {
        var store = new List<Case>();
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()))
            .Callback<Case, CancellationToken>((c, _) => store.Add(c)).Returns(Task.CompletedTask);
        cases.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string k, CancellationToken _) => store.FirstOrDefault(c => c.IdempotencyKey == k));
        var user = new User("حكيم", "01000000000");
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        users.Setup(r => r.GetRolesAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<string> { "Hakim" } as IList<string>);
        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<CaseResponseDto>(It.IsAny<Case>()))
            .Returns((Case c) => new CaseResponseDto { Id = c.Id, Title = c.Title });
        var handler = new CreateCaseCommandHandler(cases.Object, Mock.Of<IUnitOfWork>(), mapper.Object,
            Mock.Of<IFileService>(), Mock.Of<ICaseUpdateService>(), users.Object);
        CreateCaseCommand Cmd(string key) => new()
        {
            Title = "حالة", Description = "وصف", TargetAmount = 1000m,
            CaseType = CaseItemType.Monetary, CreatedBy = user.Id, IdempotencyKey = key,
            BeneficiaryContact = "01000000000", BeneficiaryAddress = "زاوية البقلي",
            ConsentAcknowledged = true
        };

        var first = await handler.Handle(Cmd("k1"), CancellationToken.None);
        var retry = await handler.Handle(Cmd("k1"), CancellationToken.None);
        var other = await handler.Handle(Cmd("k2"), CancellationToken.None);

        Assert.True(first.IsSuccess && retry.IsSuccess && other.IsSuccess);
        Assert.Equal(first.Data!.Id, retry.Data!.Id);
        Assert.NotEqual(first.Data.Id, other.Data!.Id);
        Assert.Equal(2, store.Count);
    }
}
