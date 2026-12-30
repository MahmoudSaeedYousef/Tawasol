using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// تبرع الضيف من غير حالة = تبرع عام للصندوق العام.
// من غير caseId مفيش أي استعلام على الحالات، والتبرع بيروح خزنة الصدقة،
// ولو الحالة جاية فحصها القديم بيفضل زي ما هو (404 / 409).
public class GuestDonateHandlerTests
{
    private sealed record Harness(
        GuestDonateCommandHandler Handler,
        Mock<IDonationRepository> Donations,
        Mock<ICaseRepository> Cases,
        Mock<ICaseUpdateService> Updates,
        Mock<IFileService> Files);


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
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static Harness Build(
        Case? existingCase = null, int recentGuestDonations = 0, decimal pendingSum = 0m,
        DateTime? oldestGuestDonationAt = null)
    {
        var donations = new Mock<IDonationRepository>();
        donations
            .Setup(r => r.SumPendingByCaseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pendingSum);
        donations
            .Setup(r => r.CountGuestDonationsAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(recentGuestDonations);
        donations
            .Setup(r => r.GetGuestDonationCreatedAtAsync(
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(oldestGuestDonationAt);
        donations
            .Setup(r => r.ReferenceCodeExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        donations
            .Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cases = new Mock<ICaseRepository>();
        cases
            .Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingCase);

        var files = new Mock<IFileService>();
        files
            .Setup(f => f.SaveSniffedFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/receipts/g1.pdf", "application/pdf"));

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var updates = new Mock<ICaseUpdateService>();
        updates
            .Setup(s => s.NotifyDonationPendingCreatedAsync(It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()))
            .Returns(Task.CompletedTask);
        updates
            .Setup(s => s.NotifyCaseAwaitingConfirmationAsync(
                It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string?>()))
            .Returns(Task.CompletedTask);

        var handler = new GuestDonateCommandHandler(
            cases.Object, donations.Object, files.Object, unitOfWork.Object, updates.Object,
            Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            transferMethodRepository: ChannelRepository());

        return new Harness(handler, donations, cases, updates, files);
    }

    [Fact]
    public async Task A_guest_donation_without_a_case_becomes_a_general_donation()
    {
        var h = Build();

        var result = await h.Handler.Handle(new GuestDonateCommand(Guid.Empty, 500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(6, result.Data!.ReferenceCode.Length);

        // مفيش حالة تتقرا أصلاً لما caseId فاضي
        h.Cases.Verify(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

        h.Donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d =>
                d.CaseId == null
                && d.IsGuestDonation
                && d.DonorId == null
                && d.Status == DonationStatus.Pending
                && d.Amount == 500m
                && d.RequiredWallet() == WalletCategory.SadaqaFund),
            It.IsAny<CancellationToken>()), Times.Once);

        // الحكيم بس هو اللي بيتبعتله الحدث، ومن غير caseId
        h.Updates.Verify(s => s.NotifyDonationPendingCreatedAsync(It.IsAny<Guid>(), 500m, null, null), Times.Once);
    }

    [Fact]
    public async Task A_guest_donation_on_a_published_case_stays_on_the_case()
    {
        var @case = PublishedCase();
        var h = Build(@case);

        var result = await h.Handler.Handle(new GuestDonateCommand(@case.Id, 500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        // مبلغ الضيف اتحجز في المتعهد بيه لحد قرار الحكيم
        Assert.Equal(500m, @case.PledgedAmount);
        Assert.Equal(9_500m, @case.RemainingToPledge);
        h.Donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.CaseId == @case.Id && d.RequiredWallet() == WalletCategory.CasesFund),
            It.IsAny<CancellationToken>()), Times.Once);
        h.Updates.Verify(s => s.NotifyDonationPendingCreatedAsync(It.IsAny<Guid>(), 500m, @case.Id, null), Times.Once);
    }

    [Fact]
    public async Task A_guest_donation_covering_the_target_announces_the_case_as_awaiting_confirmation()
    {
        var @case = PublishedCase();
        var h = Build(@case);

        var result = await h.Handler.Handle(
            new GuestDonateCommand(@case.Id, 10_000m, "fp", TransferMethodId: Channel.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(@case.IsAwaitingConfirmation);
        h.Updates.Verify(s => s.NotifyCaseAwaitingConfirmationAsync(
            @case.Id, 10_000m, 10_000m, @case.Title), Times.Once);
    }

    [Fact]
    public async Task A_fresh_guest_donation_has_no_donor_deadline()
    {
        // الإيصال إجباري من الأول ومفيش مهلة على المتبرع ولا
        // انتهاء تلقائي: القرار عند الحكيم
        var @case = PublishedCase();
        var h = Build(@case);

        var result = await h.Handler.Handle(new GuestDonateCommand(@case.Id, 500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Data!.ConfirmDeadline);
        h.Donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.ConfirmDeadline == null && d.Status == DonationStatus.Pending),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task An_unknown_case_is_still_refused()
    {
        var h = Build(existingCase: null);

        var result = await h.Handler.Handle(new GuestDonateCommand(Guid.NewGuid(), 500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.CaseNotFound, result.Errors!);
        h.Donations.Verify(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_case_that_is_not_published_is_still_refused()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        var h = Build(@case);

        var result = await h.Handler.Handle(new GuestDonateCommand(@case.Id, 500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.CaseNotOpen, result.Errors!);
    }

    [Fact]
    public async Task A_general_donation_can_carry_a_receipt()
    {
        var h = Build();
        var receipt = new FileModel(new MemoryStream(new byte[] { 0x25, 0x50, 0x44, 0x46 }), "transfer.jpg", "application/octet-stream");

        var result = await h.Handler.Handle(
            new GuestDonateWithReceiptCommand(Guid.Empty, 500m, "fp", receipt, TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        h.Files.Verify(f => f.SaveSniffedFileAsync(
            It.IsAny<Stream>(), "transfer.jpg", "receipts", It.IsAny<CancellationToken>()), Times.Once);
        h.Donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d =>
                d.CaseId == null
                && d.ReceiptUrl == "/uploads/receipts/g1.pdf"
                && d.ReceiptContentType == "application/pdf"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_guest_donation_bigger_than_the_remaining_is_recorded_awaiting_choice_with_code()
    {
        // هدف 2000 والمحصّل 1000: المتبقي 1000، وطلب دفع ضيف 2000
        // ما بيترفضش من غير أثر: بيتسجل محتاج اختيار الضيف بكود
        // مرجعي ثابت في الباك نفسه، ومش بيخصم من الحالة.
        var @case = new Case("عملية قلب", "وصف", null, 2_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        @case.CollectedAmount = 1_000m;
        var h = Build(@case);

        var result = await h.Handler.Handle(new GuestDonateCommand(@case.Id, 2_000m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Data!.NeedsDonorChoice);
        Assert.Equal("AwaitingDonorChoice", result.Data.Outcome);
        Assert.Equal("AMOUNT_EXCEEDS_AVAILABLE", result.Data.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.ReferenceCode));
        Assert.Equal(result.Data.ReferenceCode, result.Data.TrackingCode);
        Assert.Equal(2_000m, result.Data.Amount);
        Assert.Equal(@case.Id, result.Data.SurplusIntendedCaseId);
        Assert.Equal(@case.Title, result.Data.SurplusIntendedCaseTitle);
        Assert.Null(result.Data.CaseId);
        Assert.Equal(0m, @case.PledgedAmount);
        h.Donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.CaseId == null
                && d.SurplusIntendedCaseId == @case.Id
                && d.IsSurplusAwaitingDecision
                // الفائض فلوس وصلت ومستنية قرار الحكيم: مالوش مهلة تنتهي
                && d.ConfirmDeadline == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_second_guest_donation_sees_the_first_ones_reservation()
    {
        // أول ضيف حجز 1000 من هدف 2000، فالتاني مايقدرش يعدّي المتبقي 1000
        var @case = new Case("عملية قلب", "وصف", null, 2_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        var h = Build(@case, pendingSum: 1_000m);

        var result = await h.Handler.Handle(new GuestDonateCommand(@case.Id, 1_500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        // التاني شاف حجز الأول فالمبلغ ما كفاش: طلبه اتسجل بكود
        // محتاج اختياره، ومش اتحسب على الحالة.
        Assert.True(result.IsSuccess);
        Assert.True(result.Data!.NeedsDonorChoice);
        Assert.Equal("AMOUNT_EXCEEDS_AVAILABLE", result.Data.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Data.ReferenceCode));
        h.Donations.Verify(r => r.AddAsync(
            It.Is<Donation>(d => d.CaseId == null
                && d.SurplusIntendedCaseId == @case.Id),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_daily_cap_still_applies_to_general_donations()
    {
        var h = Build(recentGuestDonations: new DonationOptions().GuestDailyCap);

        var result = await h.Handler.Handle(new GuestDonateCommand(Guid.Empty, 500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.TooMany, result.Errors!);
        h.Donations.Verify(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task The_daily_cap_refusal_carries_a_real_retry_after()
    {
        // أقدم سجل محسوب من ٢٣ ساعة: فاضل حوالي ساعة على خروجه من
        // نافذة الـ٢٤ ساعة، والرفض لازم يقول الانتظار ده (الـendpoint
        // بيحوّله لهيدر Retry-After).
        var h = Build(
            recentGuestDonations: new DonationOptions().GuestDailyCap,
            oldestGuestDonationAt: DateTime.UtcNow.AddHours(-23));

        var result = await h.Handler.Handle(new GuestDonateCommand(Guid.Empty, 500m, "fp", TransferMethodId: Channel.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.TooMany, result.Errors!);
        Assert.NotNull(result.RetryAfterSeconds);
        Assert.InRange(result.RetryAfterSeconds!.Value, 3500, 3600);
    }
}
