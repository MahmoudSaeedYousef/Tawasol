using Moq;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Infrastructure;

// خدمة النقاط الموحدة: بتعدّل الرصيد وبتسجل حركة في السجل، وبتتجاهل الطلبات الفاضية.
public class PointsServiceTests
{
    private static User NewUser() => new("متبرع", "01000000001");

    [Fact]
    public async Task Awarding_points_updates_the_balance_and_records_the_ledger_entry()
    {
        var user = NewUser();
        var referenceId = Guid.NewGuid();

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetByIdForUpdateAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        PointsTransaction? recorded = null;
        var ledger = new Mock<IPointsTransactionRepository>();
        ledger
            .Setup(r => r.AddAsync(It.IsAny<PointsTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PointsTransaction, CancellationToken>((transaction, _) => recorded = transaction)
            .Returns(Task.CompletedTask);

        var service = new PointsService(userRepository.Object, ledger.Object);

        var awarded = await service.AwardAsync(
            user.Id, 30, PointsTransactionReason.DeliveryConfirmed,
            PointsReferenceType.InKindDonation, referenceId);

        Assert.True(awarded);
        Assert.Equal(30, user.Points);
        Assert.NotNull(recorded);
        Assert.Equal(user.Id, recorded!.UserId);
        Assert.Equal(30, recorded.Points);
        Assert.Equal(PointsTransactionReason.DeliveryConfirmed, recorded.Reason);
        Assert.Equal(PointsReferenceType.InKindDonation, recorded.ReferenceType);
        Assert.Equal(referenceId, recorded.ReferenceId);
        userRepository.Verify(r => r.UpdateAsync(user), Times.Once);
    }

    [Fact]
    public async Task Zero_points_change_nothing_and_record_nothing()
    {
        var user = NewUser();

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetByIdForUpdateAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var ledger = new Mock<IPointsTransactionRepository>();
        var service = new PointsService(userRepository.Object, ledger.Object);

        var awarded = await service.AwardAsync(
            user.Id, 0, PointsTransactionReason.FinancialDonationVerified,
            PointsReferenceType.Donation, Guid.NewGuid());

        Assert.False(awarded);
        Assert.Equal(0, user.Points);
        ledger.Verify(
            r => r.AddAsync(It.IsAny<PointsTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        userRepository.Verify(r => r.UpdateAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task An_unknown_user_records_nothing()
    {
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var ledger = new Mock<IPointsTransactionRepository>();
        var service = new PointsService(userRepository.Object, ledger.Object);

        var awarded = await service.AwardAsync(
            Guid.NewGuid(), 10, PointsTransactionReason.DeliveryConfirmed);

        Assert.False(awarded);
        ledger.Verify(
            r => r.AddAsync(It.IsAny<PointsTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
