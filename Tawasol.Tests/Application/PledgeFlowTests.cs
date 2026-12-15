using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// التعهد المالي: المبلغ بيتسجل متعهد بيه على الحالة فوراً، والحكيم بيأكده بعدين.
// وأكتر من تعهد لنفس المتبرع على نفس الحالة مسموح.
public class PledgeFlowTests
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

    private static Case PublishedCase(decimal target = 1000m)
    {
        var @case = new Case("حالة", "وصف", null, target, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static (DonateCommandHandler Handler, Mock<IDonationRepository> Donations, Mock<ICaseUpdateService> Events) Build(
        Case @case,
        bool requireReceipt = false)
    {
        var caseRepository = new Mock<ICaseRepository>();
        caseRepository.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        // البوابة بتقرأ المتعهد بيه من الداتابيز (مجموع التبرعات المعلقة)
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => @case.PledgedAmount);

        var events = new Mock<ICaseUpdateService>();
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(s => s.SaveFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("/uploads/receipts/r.pdf");

        var handler = new DonateCommandHandler(
            donations.Object,
            caseRepository.Object,
            Mock.Of<IUnitOfWork>(),
            fileService.Object,
            events.Object,
            Options.Create(new DonationOptions { RequireReceiptForCaseDonation = requireReceipt }),
            transferMethodRepository: ChannelRepository());

        return (handler, donations, events);
    }

    private static FileModel Receipt() => new(new MemoryStream([1, 2, 3]), "receipt.pdf", "application/pdf");

    private static DonateCommand Command(Case @case, decimal amount, FileModel? receipt = null, Guid? donorId = null) =>
        new(donorId ?? Guid.NewGuid(), amount, @case.Id, ProofImage: null, Receipt: receipt, TransferMethodId: Channel.Id);

    [Fact]
    public async Task A_pledge_is_recorded_on_the_case_right_away()
    {
        var @case = PublishedCase();
        var (handler, donations, _) = Build(@case);

        var result = await handler.Handle(Command(@case, 400m), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(400m, @case.PledgedAmount);
        Assert.Equal(0m, @case.CollectedAmount);
        donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.Status == DonationStatus.Pending && d.ConfirmDeadline != null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_same_donor_can_pledge_more_than_once_on_the_same_case()
    {
        var @case = PublishedCase();
        var (handler, donations, _) = Build(@case);
        var donorId = Guid.NewGuid();

        var first = await handler.Handle(Command(@case, 300m, donorId: donorId), CancellationToken.None);
        var second = await handler.Handle(Command(@case, 200m, donorId: donorId), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(500m, @case.PledgedAmount);
        donations.Verify(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task With_the_flag_on_a_pledge_without_a_receipt_is_refused()
    {
        var @case = PublishedCase();
        var (handler, donations, _) = Build(@case, requireReceipt: true);

        var result = await handler.Handle(Command(@case, 100m), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("إيصال التحويل مطلوب", result.Errors!.Single());
        Assert.Equal(0m, @case.PledgedAmount);
        donations.Verify(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task With_the_flag_off_a_pledge_without_a_receipt_is_accepted()
    {
        var @case = PublishedCase();
        var (handler, _, _) = Build(@case);

        var result = await handler.Handle(Command(@case, 100m), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task With_the_flag_on_a_pledge_with_a_receipt_is_accepted_and_stored()
    {
        var @case = PublishedCase();
        var (handler, donations, _) = Build(@case, requireReceipt: true);

        var result = await handler.Handle(Command(@case, 100m, receipt: Receipt()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.ReceiptUrl == "/uploads/receipts/r.pdf"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_pledge_bigger_than_the_remaining_is_recorded_awaiting_choice_with_code()
    {
        // طلب دفع أكبر من المتبقي ما بيترفضش من غير أثر: بيتسجل
        // محتاج اختيار المتبرع بكود مرجعي، ومش بيخصم من الحالة
        // ولا بيتحول لأي حاجة بصمت.
        var @case = PublishedCase(target: 500m);
        var (handler, donations, _) = Build(@case);

        var result = await handler.Handle(Command(@case, 600m), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var confirmation = Assert.IsType<DonationConfirmationResult>(result);
        Assert.True(confirmation.NeedsDonorChoice);
        Assert.Equal("AwaitingDonorChoice", confirmation.Outcome);
        Assert.Equal(DonationQueueConversion.SurplusAmountExceedsAvailable,
            confirmation.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(confirmation.ReferenceCode));
        Assert.Equal(600m, confirmation.Amount);
        Assert.Equal(0m, @case.PledgedAmount);
        donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.CaseId == null
                && d.SurplusIntendedCaseId == @case.Id
                && d.IsSurplusAwaitingDecision),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Covering_the_target_announces_the_case_as_awaiting_confirmation()
    {
        var @case = PublishedCase(target: 500m);
        var (handler, _, events) = Build(@case);

        await handler.Handle(Command(@case, 500m), CancellationToken.None);

        Assert.True(@case.IsAwaitingConfirmation);
        events.Verify(e => e.NotifyCaseAwaitingConfirmationAsync(
            @case.Id, 500m, 500m, @case.Title), Times.Once);
    }

    [Fact]
    public async Task A_partial_pledge_does_not_announce_the_case()
    {
        var @case = PublishedCase(target: 500m);
        var (handler, _, events) = Build(@case);

        await handler.Handle(Command(@case, 200m), CancellationToken.None);

        Assert.False(@case.IsAwaitingConfirmation);
        events.Verify(e => e.NotifyCaseAwaitingConfirmationAsync(
            It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task The_same_donor_can_pledge_in_kind_more_than_once_on_the_same_case()
    {
        var @case = PublishedCase();
        @case.AddItem("بطانية", "بطانية شتوية", CaseItemType.PhysicalItem, 5);
        var item = @case.Items.First();

        var caseRepository = new Mock<ICaseRepository>();
        caseRepository.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var inKind = new Mock<IInKindDonationRepository>();
        inKind.Setup(r => r.GetByCaseItemIdAsync(item.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<InKindDonation>());

        var caseItems = new Mock<ICaseItemRepository>();
        caseItems.Setup(r => r.GetByIdForUpdateAsync(item.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);

        var handler = new PledgeInKindDonationCommandHandler(
            caseRepository.Object,
            caseItems.Object,
            inKind.Object,
            Mock.Of<IDonationRepository>(),
            Mock.Of<IUserRepository>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ICaseUpdateService>());

        var donorId = Guid.NewGuid();
        var first = await handler.Handle(
            new PledgeInKindDonationCommand(donorId, @case.Id, item.Id, 1, ItemCondition.New, null), CancellationToken.None);
        var second = await handler.Handle(
            new PledgeInKindDonationCommand(donorId, @case.Id, item.Id, 1, ItemCondition.New, null), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        inKind.Verify(r => r.AddAsync(It.IsAny<InKindDonation>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}
