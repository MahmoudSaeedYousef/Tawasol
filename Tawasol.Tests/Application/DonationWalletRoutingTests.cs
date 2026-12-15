using Moq;
using Tawasol.Application.Features.Donations.Commands.VerifyDonation;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// اعتماد التبرع بيودّع الفلوس في الخزنة اللي الغرض بيحددها، مش في خزنة مختارة بالكود
// ومش في الخزنة اللي العميل بعتها.
public class DonationWalletRoutingTests
{
    private static VerifyDonationCommandHandler BuildHandler(
        Donation donation,
        Guid donationId,
        Mock<IWalletRepository> walletRepository)
    {
        var donationRepository = new Mock<IDonationRepository>();
        donationRepository
            .Setup(r => r.GetByIdForUpdateAsync(donationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        return new VerifyDonationCommandHandler(
            donationRepository.Object,
            Mock.Of<ITransactionRepository>(),
            Mock.Of<ICaseRepository>(),
            walletRepository.Object,
            Mock.Of<IUserRepository>(),
            Mock.Of<INotificationRepository>(),
            Mock.Of<ISmartNotificationService>(),
            unitOfWork.Object,
            Mock.Of<IPointsService>(),
            Mock.Of<ICaseUpdateService>());
    }

    private static Mock<IWalletRepository> WalletRepository()
    {
        var walletRepository = new Mock<IWalletRepository>();
        walletRepository
            .Setup(r => r.GetByCategoryForUpdateAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Wallet(WalletCategory.ZakatFund));
        return walletRepository;
    }

    [Fact]
    public async Task A_zakat_donation_on_a_case_is_deposited_in_the_zakat_wallet()
    {
        var donationId = Guid.NewGuid();
        var donation = Donation.CreateFinancial(
            Guid.NewGuid(), 300m, proofPictureUrl: null, caseId: Guid.NewGuid(),
            purpose: DonationPurpose.ZakatMal);

        var walletRepository = WalletRepository();
        var handler = BuildHandler(donation, donationId, walletRepository);

        var result = await handler.Handle(new VerifyDonationCommand(donationId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        walletRepository.Verify(
            r => r.GetByCategoryForUpdateAsync(WalletCategory.ZakatFund, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_sadaqa_donation_on_a_case_stays_in_the_cases_wallet()
    {
        var donationId = Guid.NewGuid();
        var donation = Donation.CreateFinancial(
            Guid.NewGuid(), 300m, proofPictureUrl: null, caseId: Guid.NewGuid(),
            purpose: DonationPurpose.Sadaqa);

        var walletRepository = WalletRepository();
        var handler = BuildHandler(donation, donationId, walletRepository);

        var result = await handler.Handle(new VerifyDonationCommand(donationId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        walletRepository.Verify(
            r => r.GetByCategoryForUpdateAsync(WalletCategory.CasesFund, It.IsAny<CancellationToken>()), Times.Once);
    }
}
