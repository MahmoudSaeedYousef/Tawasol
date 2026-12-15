using System.Linq.Expressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.ConfirmDelivery;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// تأكيد التسليم بيدي 10 نقاط لكل وحدة مسلّمة، والحركة بتتسجل على التعهد اللي اتسلم.
public class ConfirmDeliveryPointsTests
{
    [Fact]
    public async Task Each_delivered_unit_awards_ten_points_to_the_pledge_owner()
    {
        var donor = new User("متبرع", "01000000002");
        var @case = new Case("حالة", "وصف", null, 1000m, CaseItemType.Monetary, Guid.NewGuid());
        var item = new CaseItem(@case.Id, "بطاطين", "وصف", CaseItemType.PhysicalItem, 100);
        item.Pledge(3); // التعهد المقبول بيحجز كميته في البند

        var pledge = new InKindDonation(donor.Id, item.Id, ItemCondition.New, 3)
        {
            Status = DonationStatus.Verified
        };

        var caseItemRepository = new Mock<ICaseItemRepository>();
        caseItemRepository
            .Setup(r => r.GetByIdAsync(item.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        caseItemRepository
            .Setup(r => r.GetByIdForUpdateAsync(item.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        caseItemRepository
            .Setup(r => r.GetAllAsync(It.IsAny<Expression<Func<CaseItem, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<CaseItem> { item });

        var caseRepository = new Mock<ICaseRepository>();
        caseRepository
            .Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(@case);

        var inKindRepository = new Mock<IInKindDonationRepository>();
        inKindRepository
            .Setup(r => r.GetByCaseItemIdAsync(item.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { pledge });

        var fileService = new Mock<IFileService>();
        fileService
            .Setup(s => s.SaveFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("/uploads/deliveries/proof.jpg");

        var settings = new Mock<ISettingsService>();
        settings
            .Setup(s => s.GetBoolAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == donor.Id ? donor : null);
        userRepository
            .Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == donor.Id ? donor : null);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var pointsService = new Mock<IPointsService>();

        var handler = new ConfirmDeliveryCommandHandler(
            fileService.Object,
            unitOfWork.Object,
            caseItemRepository.Object,
            caseRepository.Object,
            inKindRepository.Object,
            userRepository.Object,
            Mock.Of<INotificationRepository>(),
            Mock.Of<ISmartNotificationService>(),
            pointsService.Object,
            Mock.Of<ICaseUpdateService>(),
            Options.Create(new LocationVerificationOptions { Enabled = false }),
            settings.Object,
            Mock.Of<ILogger<ConfirmDeliveryCommandHandler>>(),
            Mock.Of<ICaseEventCollector>());

        var result = await handler.Handle(new ConfirmDeliveryCommand
        {
            CaseItemId = item.Id,
            ConfirmedByUserId = Guid.NewGuid(),
            ConfirmedByRole = "Hakim",
            DeliveredQuantity = 3,
            Latitude = 0,
            Longitude = 0,
            DeliveryPhoto = new FileModel(new MemoryStream([1, 2, 3]), "proof.jpg", "image/jpeg")
        }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        pointsService.Verify(p => p.AwardAsync(
            donor.Id,
            30,
            PointsTransactionReason.DeliveryConfirmed,
            PointsReferenceType.InKindDonation,
            pledge.Id,
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
