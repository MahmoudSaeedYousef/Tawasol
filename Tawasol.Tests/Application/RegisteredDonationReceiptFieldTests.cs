using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.DonateToFund;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// الموبايل الحالي بيبعت صورة إيصال التحويل في proofImage وPDF الإيصال
// في receipt، والويب بيبعت الإيصال في receipt. مسارا المسجل (حالة
// وصندوق عام) لازم يقبلوا proofImage كإيصال عند غياب receipt عشان
// النسخ المثبتة تشتغل، من غير ما يتحفظ مرتين، ووجود receipt فعلي
// بيخلي proofImage صورة إثبات منفصلة زي ما هي.
public class RegisteredDonationReceiptFieldTests
{
    private static FileModel ProofImage() => new(
        new MemoryStream([0xFF, 0xD8, 0xFF]), "proof.jpg", "image/jpeg");

    private static FileModel ReceiptPdf() => new(
        new MemoryStream([0x25, 0x50, 0x44, 0x46]), "receipt.pdf", "application/pdf");

    private static TransferMethod Method() => new(
        TransferMethodKinds.InstaPay, "wasel.example@instapay", "اسم تجريبي", 1,
        noteInstruction: "تبرع");

    private static Mock<ITransferMethodRepository> TransferMethods(TransferMethod method)
    {
        var repository = new Mock<ITransferMethodRepository>();
        repository
            .Setup(r => r.GetByIdAsync(method.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(method);
        return repository;
    }

    private static Mock<IDonationRepository> Donations(List<Donation> added, Case? @case = null)
    {
        var repository = new Mock<IDonationRepository>();
        repository
            .Setup(r => r.ReferenceCodeExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        repository
            .Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Callback<Donation, CancellationToken>((donation, _) => added.Add(donation))
            .Returns(Task.CompletedTask);
        if (@case is not null)
            repository
                .Setup(r => r.SumPendingByCaseAsync(@case.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(0m);
        return repository;
    }

    private static Mock<IFileService> Files()
    {
        var files = new Mock<IFileService>();
        files
            .Setup(f => f.SaveFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Stream _, string fileName, string folder, CancellationToken _) =>
                $"/uploads/{folder}/{fileName}");
        return files;
    }

    private static Case PublishedCase()
    {
        var @case = new Case("حالة", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static DonateCommandHandler CaseHandler(
        Case @case, Mock<IDonationRepository> donations, Mock<IFileService> files,
        TransferMethod method)
    {
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(@case);

        return new DonateCommandHandler(
            donations.Object, cases.Object, Mock.Of<IUnitOfWork>(), files.Object,
            Mock.Of<ICaseUpdateService>(),
            Options.Create(new DonationOptions { RequireReceiptForCaseDonation = true }),
            transferMethodRepository: TransferMethods(method).Object);
    }

    private static DonateToFundCommandHandler FundHandler(
        Mock<IDonationRepository> donations, Mock<IFileService> files, TransferMethod method)
    {
        var wallets = new Mock<IWalletRepository>();
        wallets.Setup(r => r.GetByCategoryAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Wallet(WalletCategory.SadaqaFund));

        return new DonateToFundCommandHandler(
            wallets.Object, donations.Object, Mock.Of<ITransactionRepository>(),
            files.Object, Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>(),
            Mock.Of<ICaseRepository>(),
            Options.Create(new DonationOptions { RequireReceiptForCaseDonation = true }),
            transferMethodRepository: TransferMethods(method).Object);
    }

    // ───────── تحويل الحقول عند حدود الـendpoint ─────────

    [Fact]
    public void Proof_image_without_a_receipt_becomes_the_receipt_only()
    {
        var proof = ProofImage();

        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(proof, null);

        Assert.Null(proofImage);
        Assert.Same(proof, receipt);
    }

    [Fact]
    public void A_real_receipt_keeps_the_proof_image_separate()
    {
        var proof = ProofImage();
        var receiptUpload = ReceiptPdf();

        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(proof, receiptUpload);

        Assert.Same(proof, proofImage);
        Assert.Same(receiptUpload, receipt);
    }

    [Fact]
    public void Receipt_only_and_neither_file_stay_as_they_are()
    {
        var receiptUpload = ReceiptPdf();

        var (proofOnly, receiptOnly) = RegisteredDonationFiles.Resolve(null, receiptUpload);
        Assert.Null(proofOnly);
        Assert.Same(receiptUpload, receiptOnly);

        var (noProof, noReceipt) = RegisteredDonationFiles.Resolve(null, null);
        Assert.Null(noProof);
        Assert.Null(noReceipt);
    }

    // ───────── تبرع مسجل على حالة ─────────

    [Fact]
    public async Task A_case_donation_with_the_receipt_image_in_proof_image_is_saved_as_the_receipt()
    {
        var @case = PublishedCase();
        var method = Method();
        var added = new List<Donation>();
        var files = Files();
        var handler = CaseHandler(@case, Donations(added, @case), files, method);
        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(ProofImage(), null);

        var result = await handler.Handle(new DonateCommand(
            Guid.NewGuid(), 100m, @case.Id, proofImage,
            Receipt: receipt, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Equal("/uploads/receipts/proof.jpg", donation.ReceiptUrl);
        Assert.Equal("image/jpeg", donation.ReceiptContentType);
        Assert.Null(donation.ProofPictureUrl);
        files.Verify(f => f.SaveFileAsync(
            It.IsAny<Stream>(), It.IsAny<string>(), "receipts", It.IsAny<CancellationToken>()),
            Times.Once);
        files.Verify(f => f.SaveFileAsync(
            It.IsAny<Stream>(), It.IsAny<string>(), "donations", It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task A_case_donation_without_any_file_is_still_refused_for_a_missing_receipt()
    {
        var @case = PublishedCase();
        var method = Method();
        var added = new List<Donation>();
        var handler = CaseHandler(@case, Donations(added, @case), Files(), method);
        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(null, null);

        var result = await handler.Handle(new DonateCommand(
            Guid.NewGuid(), 100m, @case.Id, proofImage,
            Receipt: receipt, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("RECEIPT_REQUIRED", result.Errors!);
        Assert.Equal("إيصال التحويل مطلوب مع طلب الدفع.", result.Message);
        Assert.Empty(added);
    }

    [Fact]
    public async Task A_case_donation_with_a_receipt_keeps_proof_and_receipt_separate()
    {
        var @case = PublishedCase();
        var method = Method();
        var added = new List<Donation>();
        var handler = CaseHandler(@case, Donations(added, @case), Files(), method);
        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(ProofImage(), ReceiptPdf());

        var result = await handler.Handle(new DonateCommand(
            Guid.NewGuid(), 100m, @case.Id, proofImage,
            Receipt: receipt, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Equal("/uploads/donations/proof.jpg", donation.ProofPictureUrl);
        Assert.Equal("/uploads/receipts/receipt.pdf", donation.ReceiptUrl);
        Assert.Equal("application/pdf", donation.ReceiptContentType);
    }

    // ───────── تبرع مسجل للصندوق العام ─────────

    [Fact]
    public async Task A_fund_donation_with_the_receipt_image_in_proof_image_is_saved_as_the_receipt()
    {
        var method = Method();
        var added = new List<Donation>();
        var files = Files();
        var handler = FundHandler(Donations(added), files, method);
        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(ProofImage(), null);

        var result = await handler.Handle(new DonateToFundCommand(
            Guid.NewGuid(), CaseId: null, 100m, proofImage,
            Receipt: receipt, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Equal("/uploads/receipts/proof.jpg", donation.ReceiptUrl);
        Assert.Equal("image/jpeg", donation.ReceiptContentType);
        Assert.Null(donation.ProofPictureUrl);
        files.Verify(f => f.SaveFileAsync(
            It.IsAny<Stream>(), It.IsAny<string>(), "receipts", It.IsAny<CancellationToken>()),
            Times.Once);
        files.Verify(f => f.SaveFileAsync(
            It.IsAny<Stream>(), It.IsAny<string>(), "donations", It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task A_fund_donation_without_any_file_is_still_refused_for_a_missing_receipt()
    {
        var method = Method();
        var added = new List<Donation>();
        var handler = FundHandler(Donations(added), Files(), method);
        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(null, null);

        var result = await handler.Handle(new DonateToFundCommand(
            Guid.NewGuid(), CaseId: null, 100m, proofImage,
            Receipt: receipt, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("RECEIPT_REQUIRED", result.Errors!);
        Assert.Equal("إيصال التحويل مطلوب مع طلب الدفع.", result.Message);
        Assert.Empty(added);
    }

    [Fact]
    public async Task A_fund_donation_with_a_receipt_keeps_proof_and_receipt_separate()
    {
        var method = Method();
        var added = new List<Donation>();
        var handler = FundHandler(Donations(added), Files(), method);
        var (proofImage, receipt) = RegisteredDonationFiles.Resolve(ProofImage(), ReceiptPdf());

        var result = await handler.Handle(new DonateToFundCommand(
            Guid.NewGuid(), CaseId: null, 100m, proofImage,
            Receipt: receipt, TransferMethodId: method.Id),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var donation = Assert.Single(added);
        Assert.Equal("/uploads/donations/proof.jpg", donation.ProofPictureUrl);
        Assert.Equal("/uploads/receipts/receipt.pdf", donation.ReceiptUrl);
        Assert.Equal("application/pdf", donation.ReceiptContentType);
    }
}
