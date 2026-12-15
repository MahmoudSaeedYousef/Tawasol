using Moq;
using Tawasol.Application.Features.Donations.Commands.VerifyDonation;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// اعتماد التبرع لازم يقرا التبرع بقفل صف عشان اعتمادين متزامنين مايعدّوش الاتنين.
//
// مهم: الاختبار ده مش بيثبت القفل نفسه. القفل (UPDLOCK, ROWLOCK) بينفذ جوه SQL Server
// وبينفذ في ترانزاكشن، وإثباته الحقيقي محتاج SQL Server شغالة (اختبار تكامل).
// اللي بنثبته هنا حاجتين: الهاندلر بيقرا بالقفل مش بالقراءة العادية،
// والحماية المنطقية بعد القفل (Donation.Verify بترفض تبرع مش Pending) في DonationTests.
public class VerifyDonationCommandHandlerTests
{
    [Fact]
    public async Task Handler_reads_the_donation_with_a_row_lock()
    {
        var donationId = Guid.NewGuid();
        var donation = Donation.CreateFinancial(
            Guid.NewGuid(), 500m, proofPictureUrl: null, walletId: Guid.NewGuid());

        var donationRepository = new Mock<IDonationRepository>();

        donationRepository
            .Setup(r => r.GetByIdForUpdateAsync(donationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(donation);

        // أي رجوع للقراءة العادية من غير قفل بيفشل الاختبار برسالة واضحة
        donationRepository
            .Setup(r => r.GetByIdAsync(donationId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException(
                "اعتماد التبرع لازم يقرا بالقفل: GetByIdForUpdateAsync مش GetByIdAsync."));

        var walletRepository = new Mock<IWalletRepository>();
        walletRepository
            .Setup(r => r.GetByCategoryForUpdateAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Wallet(WalletCategory.GeneralFund));

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var handler = new VerifyDonationCommandHandler(
            donationRepository.Object,
            Mock.Of<ITransactionRepository>(),
            Mock.Of<ICaseRepository>(),
            walletRepository.Object,
            userRepository.Object,
            Mock.Of<INotificationRepository>(),
            Mock.Of<ISmartNotificationService>(),
            unitOfWork.Object,
            Mock.Of<IPointsService>(),
            Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(new VerifyDonationCommand(donationId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(DonationStatus.Verified, donation.Status);
        donationRepository.Verify(
            r => r.GetByIdForUpdateAsync(donationId, It.IsAny<CancellationToken>()), Times.Once);
        donationRepository.Verify(
            r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
