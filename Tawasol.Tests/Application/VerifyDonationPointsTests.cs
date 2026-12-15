using Moq;
using Tawasol.Application.Features.Donations.Commands.VerifyDonation;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// اعتماد التبرع المالي بيدي نقطة لكل 10 جنيه، والحركة بتتسجل على التبرع نفسه.
public class VerifyDonationPointsTests
{
    [Fact]
    public async Task A_financial_donation_awards_one_point_per_ten_pounds()
    {
        var donor = new User("متبرع", "01000000003");
        var donation = Donation.CreateFinancial(
            donor.Id, 550m, proofPictureUrl: null, walletId: Guid.NewGuid());
        var donationId = Guid.NewGuid();

        var donationRepository = new Mock<IDonationRepository>();
        donationRepository
            .Setup(r => r.GetByIdForUpdateAsync(donationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation);

        var walletRepository = new Mock<IWalletRepository>();
        walletRepository
            .Setup(r => r.GetByCategoryForUpdateAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Wallet(WalletCategory.GeneralFund));

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetByIdAsync(donor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donor);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var pointsService = new Mock<IPointsService>();

        var handler = new VerifyDonationCommandHandler(
            donationRepository.Object,
            Mock.Of<ITransactionRepository>(),
            Mock.Of<ICaseRepository>(),
            walletRepository.Object,
            userRepository.Object,
            Mock.Of<INotificationRepository>(),
            Mock.Of<ISmartNotificationService>(),
            unitOfWork.Object,
            pointsService.Object,
            Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new VerifyDonationCommand(donationId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        pointsService.Verify(p => p.AwardAsync(
            donor.Id,
            55,
            PointsTransactionReason.FinancialDonationVerified,
            PointsReferenceType.Donation,
            donation.Id,
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
