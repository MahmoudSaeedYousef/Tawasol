using Microsoft.Extensions.Logging;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Users.Commands.ReviewIdentity;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// الحالة المستنية تأكيد هوية صاحبها: صاحبها والحكيم بس اللي بيشوفوها،
// وأول ما الهوية تتأكد العلامة بتتشال في نفس طلب المراجعة.
public class IdentityHoldVisibilityTests
{
    private static Case HeldCase(Guid owner)
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, owner);
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        @case.HoldForIdentity();
        return @case;
    }

    [Fact]
    public void The_owner_and_the_hakim_see_the_held_case()
    {
        var owner = Guid.NewGuid();
        var @case = HeldCase(owner);

        Assert.True(CaseAccess.CanView(@case, owner, null));
        Assert.True(CaseAccess.CanView(@case, Guid.NewGuid(), CaseAccess.HakimRole));
    }

    [Fact]
    public void Nobody_else_sees_the_held_case_even_when_it_is_published()
    {
        var owner = Guid.NewGuid();
        var @case = HeldCase(owner);

        // منشورة ومرحلتها عامة، بس العلامة بتمنعها من أي حد تاني
        Assert.False(CaseAccess.CanView(@case, Guid.NewGuid(), null));
        Assert.False(CaseAccess.CanView(@case, Guid.NewGuid(), CaseAccess.ResearcherRole));
        Assert.False(CaseAccess.CanView(@case, null, null));
    }

    [Fact]
    public void Once_the_flag_is_released_the_case_is_public_again()
    {
        var owner = Guid.NewGuid();
        var @case = HeldCase(owner);
        @case.ReleaseIdentityHold();

        Assert.True(CaseAccess.CanView(@case, Guid.NewGuid(), null));
    }

    [Fact]
    public async Task Approving_the_identity_releases_every_held_case_of_the_user()
    {
        var user = new User("محمود يوسف", "01000000000");
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        var first = HeldCase(user.Id);
        var second = HeldCase(user.Id);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetAwaitingIdentityByCreatorAsync(user.Id, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<Case> { first, second });

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new ReviewIdentityCommandHandler(users.Object, cases.Object, Mock.Of<IPendingFileDeletionRepository>(), Mock.Of<IFileCleanupService>(),
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(), unitOfWork.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<ReviewIdentityCommandHandler>>());

        var result = await handler.Handle(
            new ReviewIdentityCommand(user.Id, true, null, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(first.IsAwaitingIdentity);
        Assert.False(second.IsAwaitingIdentity);

        // نفس الحفظ الواحد: فك التعليق والمراجعة بيتحفظوا مع بعض
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_rejection_does_not_release_any_case()
    {
        var user = new User("محمود يوسف", "01000000000");
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        var held = HeldCase(user.Id);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetAwaitingIdentityByCreatorAsync(user.Id, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<Case> { held });

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new ReviewIdentityCommandHandler(users.Object, cases.Object, Mock.Of<IPendingFileDeletionRepository>(), Mock.Of<IFileCleanupService>(),
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(), unitOfWork.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<ReviewIdentityCommandHandler>>());

        var result = await handler.Handle(
            new ReviewIdentityCommand(user.Id, false, "مش واضحة", Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(held.IsAwaitingIdentity);
    }
}
