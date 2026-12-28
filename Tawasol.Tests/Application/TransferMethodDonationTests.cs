using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Admin.Commands.SaveTransferMethod;
using Tawasol.Application.Features.Admin.Commands.SetTransferMethodEnabled;
using Tawasol.Application.Features.Admin.Queries.GetTransferMethodChangeLogs;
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

// قناة الدفع إجبارية: يوزرنيم/IPA إنستاباي وكلمة ملاحظة، ولقطة القناة
// كاملة على التبرع (مسجل وضيف، حالة وعام)، ورفض من غير قناة أو بقناة
// معطلة/مش موجودة، وسجل تغييرات طرق التحويل. كل المعرّفات أمثلة تجريبية.
public class TransferMethodDonationTests
{
    private static TransferMethod InstaPayMethod(bool enabled = true)
    {
        var method = new TransferMethod(
            TransferMethodKinds.InstaPay, "wasel.example@instapay", "اسم تجريبي", 1,
            noteInstruction: "تبرع",
            paymentLink: "https://ipn.eg/S/wasel.example/instapay/EXAMPLE");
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
            Mock.Of<ICaseUpdateService>(), Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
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
        Assert.Equal("wasel.example@instapay", donation.TransferMethodNumber);
        Assert.Equal("اسم تجريبي", donation.TransferMethodRecipientName);
        Assert.Equal("تبرع", donation.TransferMethodNoteInstruction);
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
            Mock.Of<ICaseRepository>(), Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            transferMethodRepository: TransferMethods(method).Object);

        var result = await handler.Handle(new DonateToFundCommand(
            Guid.NewGuid(), CaseId: null, 100m, ProofImage: null, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Null(donation.CaseId);
        Assert.Equal(method.Id, donation.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, donation.TransferMethodKind);
        Assert.Equal("wasel.example@instapay", donation.TransferMethodNumber);
        Assert.Equal("اسم تجريبي", donation.TransferMethodRecipientName);
        Assert.Equal("تبرع", donation.TransferMethodNoteInstruction);
    }

    [Fact]
    public async Task A_registered_general_donation_on_a_disabled_channel_is_refused()
    {
        var method = InstaPayMethod(enabled: false);
        var added = new List<Donation>();

        var handler = new DonateToFundCommandHandler(
            Mock.Of<IWalletRepository>(), Donations(added).Object, Mock.Of<ITransactionRepository>(),
            Mock.Of<IFileService>(), Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>(),
            Mock.Of<ICaseRepository>(), Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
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
            Mock.Of<ICaseUpdateService>(), Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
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
        Assert.Equal("wasel.example@instapay", donation.TransferMethodNumber);
        Assert.Equal("اسم تجريبي", donation.TransferMethodRecipientName);
        Assert.Equal("تبرع", donation.TransferMethodNoteInstruction);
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
        Assert.Equal("wasel.example@instapay", donation.TransferMethodNumber);
        Assert.Equal("اسم تجريبي", donation.TransferMethodRecipientName);
        Assert.Equal("تبرع", donation.TransferMethodNoteInstruction);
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

    // ───────── القناة إجبارية: من غيرها الطلب بيترفض ─────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_guest_donation_without_a_channel_is_refused(bool emptyId)
    {
        var added = new List<Donation>();
        var handler = GuestHandler(Donations(added), TransferMethods(InstaPayMethod()).Object);

        var result = await handler.Handle(
            new GuestDonateCommand(Guid.Empty, 100m, "fp",
                TransferMethodId: emptyId ? Guid.Empty : null), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(TransferMethodSelection.RequiredError, result.Errors!);
        Assert.Equal(TransferMethodSelection.RequiredMessage, result.Message);
        Assert.Empty(added);
    }

    [Fact]
    public async Task A_guest_donation_with_a_receipt_but_no_channel_is_refused()
    {
        var added = new List<Donation>();
        var handler = GuestHandler(Donations(added), TransferMethods(InstaPayMethod()).Object);
        var receipt = new FileModel(
            new MemoryStream([0x25, 0x50, 0x44, 0x46]), "receipt.pdf", "application/pdf");

        var result = await handler.Handle(new GuestDonateWithReceiptCommand(
            Guid.Empty, 100m, "fp", receipt), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.TransferMethodRequired, result.Errors!);
        Assert.Empty(added);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_registered_case_donation_without_a_channel_is_refused(bool emptyId)
    {
        var @case = PublishedCase();
        var added = new List<Donation>();
        var handler = DonateHandler(@case, Donations(added), TransferMethods(InstaPayMethod()).Object);

        var result = await handler.Handle(new DonateCommand(
            Guid.NewGuid(), 100m, @case.Id, ProofImage: null,
            TransferMethodId: emptyId ? Guid.Empty : null),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(TransferMethodSelection.RequiredError, result.Errors!);
        Assert.Equal(TransferMethodSelection.RequiredMessage, result.Message);
        Assert.Empty(added);
        Assert.Equal(0m, @case.PledgedAmount);
    }

    [Fact]
    public async Task A_registered_general_donation_without_a_channel_is_refused()
    {
        var added = new List<Donation>();

        var handler = new DonateToFundCommandHandler(
            Mock.Of<IWalletRepository>(), Donations(added).Object, Mock.Of<ITransactionRepository>(),
            Mock.Of<IFileService>(), Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>(),
            Mock.Of<ICaseRepository>(), Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            transferMethodRepository: TransferMethods(InstaPayMethod()).Object);

        var result = await handler.Handle(new DonateToFundCommand(
            Guid.NewGuid(), CaseId: null, 100m, ProofImage: null),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(TransferMethodSelection.RequiredError, result.Errors!);
        Assert.Empty(added);
    }

    [Fact]
    public async Task The_snapshot_survives_a_later_change_to_the_method()
    {
        var method = InstaPayMethod();
        var donation = Donation.CreateGuest(100m, caseId: null, "482936");
        donation.RecordTransferMethod(method);

        // الطريقة اتغيرت واتوقفت بعد التبرع: اللقطة على التبرع زي ما هي
        method.Update(TransferMethodKinds.VodafoneCash, "01000000000", "اسم تاني", 2, null);
        method.SetEnabled(false, null);

        Assert.Equal(TransferMethodKinds.InstaPay, donation.TransferMethodKind);
        Assert.Equal("wasel.example@instapay", donation.TransferMethodNumber);
        Assert.Equal("اسم تجريبي", donation.TransferMethodRecipientName);
        Assert.Equal("تبرع", donation.TransferMethodNoteInstruction);
        Assert.Equal(
            "https://ipn.eg/S/wasel.example/instapay/EXAMPLE",
            donation.TransferMethodPaymentLink);
    }

    // ───────── سجل تغييرات طرق التحويل ─────────

    private static Mock<ITransferMethodRepository> ChangeLogRepository(
        List<TransferMethodChangeLog> logs, TransferMethod? existing = null)
    {
        var repository = new Mock<ITransferMethodRepository>();
        repository
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);
        repository
            .Setup(r => r.AddAsync(It.IsAny<TransferMethod>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        repository
            .Setup(r => r.AddChangeLogAsync(
                It.IsAny<TransferMethodChangeLog>(), It.IsAny<CancellationToken>()))
            .Callback<TransferMethodChangeLog, CancellationToken>((log, _) => logs.Add(log))
            .Returns(Task.CompletedTask);
        repository
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return repository;
    }

    [Fact]
    public async Task Creating_a_transfer_method_writes_a_change_log()
    {
        var logs = new List<TransferMethodChangeLog>();
        var actor = Guid.NewGuid();
        var handler = new SaveTransferMethodCommandHandler(
            ChangeLogRepository(logs).Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            null, TransferMethodKinds.InstaPay, "wasel.example@instapay", "اسم تجريبي", 1, actor,
            NoteInstruction: "تبرع"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var log = Assert.Single(logs);
        Assert.Equal(result.Data!.Id, log.TransferMethodId);
        Assert.Equal(TransferMethodChangeActions.Created, log.Action);
        Assert.Equal(actor, log.ActorId);
        Assert.Null(log.OldKind);
        Assert.Null(log.OldNumber);
        Assert.Equal(TransferMethodKinds.InstaPay, log.NewKind);
        Assert.Equal("wasel.example@instapay", log.NewNumber);
        Assert.Equal("اسم تجريبي", log.NewRecipientName);
        Assert.Equal("تبرع", log.NewNoteInstruction);
        Assert.True(log.NewIsEnabled);
    }

    [Fact]
    public async Task Updating_a_transfer_method_logs_before_and_after()
    {
        var method = InstaPayMethod();
        var logs = new List<TransferMethodChangeLog>();
        var actor = Guid.NewGuid();
        var handler = new SaveTransferMethodCommandHandler(
            ChangeLogRepository(logs, method).Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            method.Id, TransferMethodKinds.InstaPay, "wasel.new@instapay", "اسم جديد", 3, actor,
            NoteInstruction: "زكاة"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var log = Assert.Single(logs);
        Assert.Equal(TransferMethodChangeActions.Updated, log.Action);
        Assert.Equal(actor, log.ActorId);
        Assert.Equal("wasel.example@instapay", log.OldNumber);
        Assert.Equal("اسم تجريبي", log.OldRecipientName);
        Assert.Equal("تبرع", log.OldNoteInstruction);
        Assert.Equal(1, log.OldDisplayOrder);
        Assert.Equal("wasel.new@instapay", log.NewNumber);
        Assert.Equal("اسم جديد", log.NewRecipientName);
        Assert.Equal("زكاة", log.NewNoteInstruction);
        Assert.Equal(3, log.NewDisplayOrder);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Enabling_or_disabling_a_transfer_method_is_logged(bool enable)
    {
        var method = InstaPayMethod(enabled: !enable);
        var logs = new List<TransferMethodChangeLog>();
        var actor = Guid.NewGuid();
        var handler = new SetTransferMethodEnabledCommandHandler(
            ChangeLogRepository(logs, method).Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(
            new SetTransferMethodEnabledCommand(method.Id, enable, actor), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var log = Assert.Single(logs);
        Assert.Equal(
            enable ? TransferMethodChangeActions.Enabled : TransferMethodChangeActions.Disabled,
            log.Action);
        Assert.Equal(actor, log.ActorId);
        Assert.Equal(!enable, log.OldIsEnabled);
        Assert.Equal(enable, log.NewIsEnabled);
        Assert.Equal("wasel.example@instapay", log.NewNumber);
    }

    [Fact]
    public async Task The_change_log_query_returns_before_and_after_for_the_hakim()
    {
        var method = InstaPayMethod();
        var before = TransferMethodState.Capture(method);
        method.Update(TransferMethodKinds.InstaPay, "wasel.new@instapay", "اسم جديد", 1, null);
        var actor = Guid.NewGuid();
        var log = new TransferMethodChangeLog(
            method, TransferMethodChangeActions.Updated, actor, before);

        var repository = new Mock<ITransferMethodRepository>();
        repository
            .Setup(r => r.GetChangeLogsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([log]);

        var result = await new GetTransferMethodChangeLogsQueryHandler(repository.Object)
            .Handle(new GetTransferMethodChangeLogsQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Data!);
        Assert.Equal(TransferMethodChangeActions.Updated, item.Action);
        Assert.Equal(actor, item.ActorId);
        Assert.Equal("wasel.example@instapay", item.Old!.Number);
        Assert.Equal("wasel.new@instapay", item.New.Number);
        Assert.Equal("اسم جديد", item.New.RecipientName);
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
        Assert.Equal("wasel.example@instapay", pendingItem.TransferMethodNumber);
        Assert.Equal("اسم تجريبي", pendingItem.TransferMethodRecipientName);
        Assert.Equal("تبرع", pendingItem.TransferMethodNoteInstruction);
        Assert.Equal(
            "https://ipn.eg/S/wasel.example/instapay/EXAMPLE",
            pendingItem.TransferMethodPaymentLink);

        var admin = await new GetAdminDonationsQueryHandler(
                donations.Object, Mock.Of<ICaseRepository>(), users.Object)
            .Handle(new GetAdminDonationsQuery(Guid.NewGuid()), CancellationToken.None);
        var adminItem = Assert.Single(admin.Data!.Items);
        Assert.Equal(method.Id, adminItem.TransferMethodId);
        Assert.Equal(TransferMethodKinds.InstaPay, adminItem.TransferMethodKind);
        Assert.Equal("wasel.example@instapay", adminItem.TransferMethodNumber);
        Assert.Equal("اسم تجريبي", adminItem.TransferMethodRecipientName);
        Assert.Equal("تبرع", adminItem.TransferMethodNoteInstruction);
        Assert.Equal(
            "https://ipn.eg/S/wasel.example/instapay/EXAMPLE",
            adminItem.TransferMethodPaymentLink);
    }

    // ───────── رابط الدفع InstaPay ─────────

    [Fact]
    public async Task A_valid_instapay_payment_link_is_saved_trimmed_and_logged()
    {
        var logs = new List<TransferMethodChangeLog>();
        var repository = new Mock<ITransferMethodRepository>();
        TransferMethod? added = null;
        repository
            .Setup(r => r.AddAsync(It.IsAny<TransferMethod>(), It.IsAny<CancellationToken>()))
            .Callback<TransferMethod, CancellationToken>((method, _) => added = method)
            .Returns(Task.CompletedTask);
        repository
            .Setup(r => r.AddChangeLogAsync(
                It.IsAny<TransferMethodChangeLog>(), It.IsAny<CancellationToken>()))
            .Callback<TransferMethodChangeLog, CancellationToken>((log, _) => logs.Add(log))
            .Returns(Task.CompletedTask);
        repository
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var handler = new SaveTransferMethodCommandHandler(
            repository.Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            null, TransferMethodKinds.InstaPay, "wasel.example@instapay", "اسم تجريبي", 1,
            Guid.NewGuid(),
            PaymentLink: "  https://ipn.eg/S/wasel.example/instapay/EXAMPLE  "),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            "https://ipn.eg/S/wasel.example/instapay/EXAMPLE", result.Data!.PaymentLink);
        Assert.Equal(
            "https://ipn.eg/S/wasel.example/instapay/EXAMPLE", added!.PaymentLink);
        var log = Assert.Single(logs);
        Assert.Null(log.OldPaymentLink);
        Assert.Equal(
            "https://ipn.eg/S/wasel.example/instapay/EXAMPLE", log.NewPaymentLink);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_payment_link_is_accepted_as_null(string? paymentLink)
    {
        var repository = new Mock<ITransferMethodRepository>();
        TransferMethod? added = null;
        repository
            .Setup(r => r.AddAsync(It.IsAny<TransferMethod>(), It.IsAny<CancellationToken>()))
            .Callback<TransferMethod, CancellationToken>((method, _) => added = method)
            .Returns(Task.CompletedTask);
        repository
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var handler = new SaveTransferMethodCommandHandler(
            repository.Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            null, TransferMethodKinds.VodafoneCash, "01000000000", null, 1, Guid.NewGuid(),
            PaymentLink: paymentLink), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Data!.PaymentLink);
        Assert.Null(added!.PaymentLink);
    }

    [Theory]
    [InlineData("http://ipn.eg/S/wasel.example/instapay/EXAMPLE")]
    [InlineData("https://www.ipn.eg/S/wasel.example/instapay/EXAMPLE")]
    [InlineData("https://ipn.eg.example.com/S/wasel.example/instapay/EXAMPLE")]
    [InlineData("https://example.com/S/wasel.example/instapay/EXAMPLE")]
    [InlineData("ipn.eg/S/wasel.example/instapay/EXAMPLE")]
    [InlineData("https://ipn.eg/S/wasel example/instapay/EXAMPLE")]
    public async Task A_payment_link_outside_official_instapay_is_refused(string paymentLink)
    {
        var repository = new Mock<ITransferMethodRepository>();
        var handler = new SaveTransferMethodCommandHandler(
            repository.Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            null, TransferMethodKinds.InstaPay, "wasel.example@instapay", null, 1,
            Guid.NewGuid(), PaymentLink: paymentLink), CancellationToken.None);

        Assert.False(result.IsSuccess);
        repository.Verify(
            r => r.AddAsync(It.IsAny<TransferMethod>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Updating_the_payment_link_logs_before_and_after()
    {
        var method = InstaPayMethod();
        var logs = new List<TransferMethodChangeLog>();
        var handler = new SaveTransferMethodCommandHandler(
            ChangeLogRepository(logs, method).Object, Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new SaveTransferMethodCommand(
            method.Id, TransferMethodKinds.InstaPay, "wasel.example@instapay", "اسم تجريبي", 1,
            Guid.NewGuid(), NoteInstruction: "تبرع", PaymentLink: null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Data!.PaymentLink);
        var log = Assert.Single(logs);
        Assert.Equal(
            "https://ipn.eg/S/wasel.example/instapay/EXAMPLE", log.OldPaymentLink);
        Assert.Null(log.NewPaymentLink);
    }
}
