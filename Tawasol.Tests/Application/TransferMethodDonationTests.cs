using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Admin.Commands.SaveTransferMethod;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.DonateToFund;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Features.Donations.Queries.GetAdminDonations;
using Tawasol.Application.Features.Donations.Queries.GetPendingDonations;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// إقفال تعليمات التبرع: يوزرنيم/IPA إنستاباي، كلمة ملاحظة اختيارية،
// وتسجيل قناة الدفع المختارة على التبرع (مسجل وضيف، حالة وعام) مع رفض
// قناة معطلة أو مش موجودة. كل المعرّفات هنا أمثلة تجريبية مش بيانات حقيقية.
public class TransferMethodDonationTests
{
    private static TransferMethod InstaPayMethod(bool enabled = true)
    {
        var method = new TransferMethod(
            TransferMethodKinds.InstaPay, "wasel.example@instapay", "اسم تجريبي", 1,
            noteInstruction: "تبرع");
        if (!enabled)
            method.SetEnabled(false, null);
        return method;
    }

    private static Mock<ITransferMethodRepository> TransferMethods(TransferMethod? method)
    {
        var repository = new Mock<ITransferMethodRepository>();
        repository
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
                method is not null && method.Id == id ? method : null);
        return repository;
    }

    private static Mock<IDonationRepository> Donations(List<Donation> added)
    {
        var repository = new Mock<IDonationRepository>();
        repository
            .Setup(r => r.ReferenceCodeExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        repository
            .Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Callback<Donation, CancellationToken>((donation, _) => added.Add(donation))
            .Returns(Task.CompletedTask);
        return repository;
    }

    private static Case PublishedCase()
    {
        var @case = new Case("حالة", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    // ───────── يوزرنيم إنستاباي وكلمة الملاحظة ─────────

    [Theory]
    [InlineData("wasel.example@instapay")]
    [InlineData("wasel-charity@instapay")]
    [InlineData("wasel_charity")]
    [InlineData("wasel.charity-1@instapay")]
    public async Task An_instapay_username_is_accepted_with_its_note_instruction(string number)
    {
        var repository = new Mock<ITransferMethodRepository>();
        TransferMethod? added = null;
        repository
            .Setup(r => r.AddAsync(It.IsAny<TransferMethod>(), It.IsAny<CancellationToken>()))
            .Callback<TransferMethod, CancellationToken>((method, _) => added = method)
            .Returns(Task.CompletedTask);

        var handler = new SaveTransferMethodCommandHandler(
            repository.Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            null, TransferMethodKinds.InstaPay, number, "اسم تجريبي", 1, Guid.NewGuid(),
            NoteInstruction: "  تبرع  "), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(number, result.Data!.Number);
        Assert.Equal("تبرع", result.Data.NoteInstruction);
        Assert.Equal("تبرع", added!.NoteInstruction);
    }

    [Theory]
    [InlineData(TransferMethodKinds.VodafoneCash, "wasel.example@instapay")]
    [InlineData(TransferMethodKinds.Wallet, "wasel-charity")]
    [InlineData(TransferMethodKinds.InstaPay, "wasel example@instapay")]
    [InlineData(TransferMethodKinds.InstaPay, "wasel#example")]
    [InlineData(TransferMethodKinds.InstaPay, "@instapay")]
    [InlineData(TransferMethodKinds.InstaPay, "wasel@")]
    [InlineData(TransferMethodKinds.InstaPay, "wasel@@instapay")]
    public async Task An_invalid_transfer_identifier_is_refused(string kind, string number)
    {
        var repository = new Mock<ITransferMethodRepository>();
        var handler = new SaveTransferMethodCommandHandler(
            repository.Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            null, kind, number, null, 1, Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        repository.Verify(
            r => r.AddAsync(It.IsAny<TransferMethod>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_note_instruction_longer_than_the_limit_is_refused()
    {
        var handler = new SaveTransferMethodCommandHandler(
            Mock.Of<ITransferMethodRepository>(), Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            null, TransferMethodKinds.InstaPay, "wasel.example@instapay", null, 1, Guid.NewGuid(),
            NoteInstruction: new string('ا', 121)), CancellationToken.None);

        Assert.False(result.IsSuccess);
    }

    // ───────── تبرع مسجل على حالة ─────────

    private static DonateCommandHandler DonateHandler(
        Case @case, Mock<IDonationRepository> donations, ITransferMethodRepository transferMethods)
    {
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(@case);
        donations.Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0m);

        return new DonateCommandHandler(
            donations.Object, cases.Object, Mock.Of<IUnitOfWork>(), Mock.Of<IFileService>(),
            Mock.Of<ICaseUpdateService>(), Options.Create(new DonationOptions()),
            transferMethodRepository: transferMethods);
    }

    [Fact]
    public async Task A_registered_case_donation_records_the_chosen_channel()
    {
        var @case = PublishedCase();
        var method = InstaPayMethod();
        var added = new List<Donation>();
        var handler = DonateHandler(@case, Donations(added), TransferMethods(method).Object);

        var result = await handler.Handle(new DonateCommand(
            Guid.NewGuid(), 100m, @case.Id, ProofImage: null, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Equal(method.Id, donation.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, donation.TransferMethodKind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_registered_donation_on_a_disabled_or_unknown_channel_is_refused(bool unknown)
    {
        var @case = PublishedCase();
        var method = InstaPayMethod(enabled: false);
        var added = new List<Donation>();
        var handler = DonateHandler(@case, Donations(added), TransferMethods(method).Object);

        var result = await handler.Handle(new DonateCommand(
            Guid.NewGuid(), 100m, @case.Id, ProofImage: null,
            TransferMethodId: unknown ? Guid.NewGuid() : method.Id),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(TransferMethodSelection.InvalidError, result.Errors!);
        Assert.Empty(added);
        Assert.Equal(0m, @case.PledgedAmount);
    }

    // ───────── تبرع مسجل عام ─────────

    [Fact]
    public async Task A_registered_general_donation_records_the_chosen_channel()
    {
        var method = InstaPayMethod();
        var added = new List<Donation>();
        var wallets = new Mock<IWalletRepository>();
        wallets.Setup(r => r.GetByCategoryAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Wallet(WalletCategory.SadaqaFund));

        var handler = new DonateToFundCommandHandler(
            wallets.Object, Donations(added).Object, Mock.Of<ITransactionRepository>(),
            Mock.Of<IFileService>(), Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>(),
            Mock.Of<ICaseRepository>(), Options.Create(new DonationOptions()),
            transferMethodRepository: TransferMethods(method).Object);

        var result = await handler.Handle(new DonateToFundCommand(
            Guid.NewGuid(), CaseId: null, 100m, ProofImage: null, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Null(donation.CaseId);
        Assert.Equal(method.Id, donation.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, donation.TransferMethodKind);
    }

    [Fact]
    public async Task A_registered_general_donation_on_a_disabled_channel_is_refused()
    {
        var method = InstaPayMethod(enabled: false);
        var added = new List<Donation>();

        var handler = new DonateToFundCommandHandler(
            Mock.Of<IWalletRepository>(), Donations(added).Object, Mock.Of<ITransactionRepository>(),
            Mock.Of<IFileService>(), Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>(),
            Mock.Of<ICaseRepository>(), Options.Create(new DonationOptions()),
            transferMethodRepository: TransferMethods(method).Object);

        var result = await handler.Handle(new DonateToFundCommand(
            Guid.NewGuid(), CaseId: null, 100m, ProofImage: null, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(TransferMethodSelection.InvalidError, result.Errors!);
        Assert.Empty(added);
    }

    // ───────── تبرع ضيف ─────────

    private static GuestDonateCommandHandler GuestHandler(
        Mock<IDonationRepository> donations, ITransferMethodRepository transferMethods, Case? @case = null)
    {
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(@case);
        donations.Setup(r => r.SumPendingByCaseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0m);
        donations.Setup(r => r.CountGuestDonationsAsync(
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var files = new Mock<IFileService>();
        files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/receipts/g1.pdf", "application/pdf"));

        return new GuestDonateCommandHandler(
            cases.Object, donations.Object, files.Object, Mock.Of<IUnitOfWork>(),
            Mock.Of<ICaseUpdateService>(), Options.Create(new DonationOptions()),
            transferMethodRepository: transferMethods);
    }

    [Fact]
    public async Task A_guest_general_donation_with_a_receipt_records_the_chosen_channel()
    {
        var method = InstaPayMethod();
        var added = new List<Donation>();
        var handler = GuestHandler(Donations(added), TransferMethods(method).Object);
        var receipt = new FileModel(
            new MemoryStream([0x25, 0x50, 0x44, 0x46]), "receipt.pdf", "application/pdf");

        var result = await handler.Handle(new GuestDonateWithReceiptCommand(
            Guid.Empty, 100m, "fp", receipt, TransferMethodId: method.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.True(donation.IsGuestDonation);
        Assert.Null(donation.CaseId);
        Assert.Equal(method.Id, donation.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, donation.TransferMethodKind);
    }

    [Fact]
    public async Task A_guest_case_donation_records_the_chosen_channel()
    {
        var @case = PublishedCase();
        var method = InstaPayMethod();
        var added = new List<Donation>();
        var handler = GuestHandler(Donations(added), TransferMethods(method).Object, @case);

        var result = await handler.Handle(new GuestDonateCommand(
            @case.Id, 100m, "fp", TransferMethodId: method.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Equal(@case.Id, donation.CaseId);
        Assert.Equal(method.Id, donation.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, donation.TransferMethodKind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_guest_donation_on_a_disabled_or_unknown_channel_is_refused(bool unknown)
    {
        var method = InstaPayMethod(enabled: false);
        var added = new List<Donation>();
        var handler = GuestHandler(Donations(added), TransferMethods(method).Object);

        var result = await handler.Handle(new GuestDonateCommand(
            Guid.Empty, 100m, "fp",
            TransferMethodId: unknown ? Guid.NewGuid() : method.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.TransferMethodInvalid, result.Errors!);
        Assert.Empty(added);
    }

    [Fact]
    public async Task A_donation_without_a_channel_still_works_for_old_clients()
    {
        var added = new List<Donation>();
        var handler = GuestHandler(Donations(added), TransferMethods(null).Object);

        var result = await handler.Handle(
            new GuestDonateCommand(Guid.Empty, 100m, "fp"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Null(donation.TransferMethodId);
        Assert.Null(donation.TransferMethodKind);
    }

    // ───────── ظهور القناة للحكيم ─────────

    [Fact]
    public async Task The_hakim_lists_show_the_recorded_channel()
    {
        var method = InstaPayMethod();
        var donation = Donation.CreateGuest(100m, caseId: null, "482936");
        donation.RecordTransferMethod(method);

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.GetByStatusAsync(DonationStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync([donation]);
        donations.Setup(r => r.GetAllFinancialAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([donation]);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([CaseAccess.HakimRole]);
        users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var pending = await new GetPendingDonationsQueryHandler(
                donations.Object, Mock.Of<ICaseRepository>(), users.Object)
            .Handle(new GetPendingDonationsQuery(), CancellationToken.None);
        var pendingItem = Assert.Single(pending.Data!);
        Assert.Equal(method.Id, pendingItem.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, pendingItem.TransferMethodKind);

        var admin = await new GetAdminDonationsQueryHandler(
                donations.Object, Mock.Of<ICaseRepository>(), users.Object)
            .Handle(new GetAdminDonationsQuery(Guid.NewGuid()), CancellationToken.None);
        var adminItem = Assert.Single(admin.Data!.Items);
        Assert.Equal(method.Id, adminItem.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, adminItem.TransferMethodKind);
    }
}
