using Microsoft.Extensions.Logging;
using Moq;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Admin.Commands.SetUserActive;
using Tawasol.Application.Interfaces.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// التفعيل بيروح لـSetUserActiveAsync، والتعطيل بيروح لـSuspendUserAsync
// عشان السبب يوصل للخدمة ويتحفظ مع وقت التعطيل.
public class SetUserActiveHandlerTests
{
    [Fact]
    public async Task Activation_goes_through_the_plain_set_active_path()
    {
        var admin = new Mock<IUserAdminService>();
        admin.Setup(s => s.SetUserActiveAsync(It.IsAny<Guid>(), true, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(Result<bool>.Success(true));

        var handler = new SetUserActiveCommandHandler(admin.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<SetUserActiveCommandHandler>>());
        var userId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var result = await handler.Handle(new SetUserActiveCommand(userId, true, actorId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        admin.Verify(s => s.SetUserActiveAsync(userId, true, actorId, It.IsAny<CancellationToken>()), Times.Once);
        admin.Verify(s => s.SuspendUserAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Suspension_passes_the_reason_to_the_service()
    {
        var admin = new Mock<IUserAdminService>();
        admin.Setup(s => s.SuspendUserAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(Result<bool>.Success(true));

        var handler = new SetUserActiveCommandHandler(admin.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<SetUserActiveCommandHandler>>());
        var userId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var result = await handler.Handle(new SuspendUserCommand(userId, "مخالفة", actorId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        admin.Verify(s => s.SuspendUserAsync(userId, "مخالفة", actorId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_failure_from_the_service_is_returned_as_is()
    {
        var admin = new Mock<IUserAdminService>();
        admin.Setup(s => s.SuspendUserAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(Result<bool>.Failure("ما ينفعش تعطّل آخر حكيم شغال في النظام."));

        var handler = new SetUserActiveCommandHandler(admin.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<SetUserActiveCommandHandler>>());

        var result = await handler.Handle(new SuspendUserCommand(Guid.NewGuid(), "مخالفة", Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors!, e => e.Contains("آخر حكيم"));
    }
}
