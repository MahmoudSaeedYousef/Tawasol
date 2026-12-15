using Moq;
using Tawasol.Application.Features.Cases.Commands.ApproveCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// الحكيم يقبل الحالة الجديدة على طول، من غير ما البحث الميداني يبقى خطوة إجبارية
public class ApprovePendingCaseTests
{
    private static Case PendingCase() =>
        new("حالة جديدة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

    [Fact]
    public async Task The_hakim_approves_a_pending_case_that_was_never_researched()
    {
        var @case = PendingCase();

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var notifications = new Mock<INotificationRepository>();

        var handler = new ApproveCaseCommandHandler(
            cases.Object, users.Object, notifications.Object,
            Mock.Of<ISmartNotificationService>(), Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>());

        var result = await handler.Handle(
            new ApproveCaseCommand(@case.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(CaseStatus.Published, @case.Status);
        Assert.NotNull(@case.ApprovedAt);

        // مفيش تقرير بحث، فمفيش إشعار لباحث: الاعتماد مابيعتمدش على وجود بحث
        notifications.Verify(
            r => r.AddAsync(It.IsAny<Notification>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
