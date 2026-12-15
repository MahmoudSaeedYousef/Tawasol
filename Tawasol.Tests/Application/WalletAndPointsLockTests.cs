using Moq;
using Tawasol.Application.Features.Donations.Commands.VerifyDonation;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// ملاحظة التدقيق 4: رصيد الخزنة ونقاط المستخدم كانوا بيتقروا قراءة عادية
// قبل التعديل، فاعتمادان متزامنان لنفس الخزنة (أو منحتان لنفس المستخدم)
// كان ممكن واحد منهم يضيع من الرصيد بينما الدفتر مسجل الاتنين.
//
// مهم: الاختبارات دي مش بتثبت القفل نفسه. القفل (UPDLOCK, ROWLOCK) بينفذ
// جوه SQL Server في ترانزاكشن، وإثباته الحقيقي محتاج اختبار تكامل على
// SQL Server شغالة، وده مش موجود في الريبو. اللي بيتثبت هنا: المسارات
// بتقرا بالقفل مش بالقراءة العادية، وتحديثان ورا بعض بيجمعوا صح.
public class WalletAndPointsLockTests
{
    [Fact]
    public async Task Verifying_two_donations_reads_the_wallet_with_a_lock_and_sums_both_deposits()
    {
        var wallet = new Wallet(WalletCategory.GeneralFund);

        var walletRepository = new Mock<IWalletRepository>();
        walletRepository
            .Setup(r => r.GetByCategoryForUpdateAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        // أي رجوع للقراءة العادية من غير قفل بيفشل الاختبار برسالة واضحة
        walletRepository
            .Setup(r => r.GetByCategoryAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException(
                "إيداع الخزنة لازم يقرا بالقفل: GetByCategoryForUpdateAsync مش GetByCategoryAsync."));

        var first = Donation.CreateFinancial(
            Guid.NewGuid(), 500m, proofPictureUrl: null, walletId: wallet.Id);
        var second = Donation.CreateFinancial(
            Guid.NewGuid(), 300m, proofPictureUrl: null, walletId: wallet.Id);
        var donations = new Dictionary<Guid, Donation>
        {
            [Guid.NewGuid()] = first,
            [Guid.NewGuid()] = second
        };

        var donationRepository = new Mock<IDonationRepository>();
        donationRepository
            .Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => donations[id]);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var handler = new VerifyDonationCommandHandler(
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

        foreach (var id in donations.Keys)
        {
            var result = await handler.Handle(new VerifyDonationCommand(id), CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        Assert.Equal(800m, wallet.Balance);
        walletRepository.Verify(
            r => r.GetByCategoryForUpdateAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        walletRepository.Verify(
            r => r.GetByCategoryAsync(It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Awarding_points_twice_reads_the_user_with_a_lock_and_sums_both_grants()
    {
        var user = new User("متبرع", "01000000003");

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetByIdForUpdateAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        userRepository
            .Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException(
                "منح النقاط لازم يقرا المستخدم بالقفل: GetByIdForUpdateAsync مش GetByIdAsync."));

        var ledger = new Mock<IPointsTransactionRepository>();
        var service = new PointsService(userRepository.Object, ledger.Object);

        Assert.True(await service.AwardAsync(
            user.Id, 30, PointsTransactionReason.DeliveryConfirmed,
            PointsReferenceType.InKindDonation, Guid.NewGuid()));
        Assert.True(await service.AwardAsync(
            user.Id, 20, PointsTransactionReason.FinancialDonationVerified,
            PointsReferenceType.Donation, Guid.NewGuid()));

        Assert.Equal(50, user.Points);
        userRepository.Verify(
            r => r.GetByIdForUpdateAsync(user.Id, It.IsAny<CancellationToken>()), Times.Exactly(2));
        ledger.Verify(
            r => r.AddAsync(It.IsAny<PointsTransaction>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }
}
