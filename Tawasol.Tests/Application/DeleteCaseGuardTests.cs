using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.DeleteCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Application;

// الحذف النهائي مقفول افتراضياً، ومسموح من أي حالة (مش من المقفولة بس).
public class DeleteCaseGuardTests
{
    private static DeleteCaseCommandHandler BuildHandler(bool enabled, Mock<ICaseRepository> caseRepository) =>
        new(
            caseRepository.Object,
            Mock.Of<IPendingFileDeletionRepository>(),
            Mock.Of<IFileCleanupService>(),
            Mock.Of<ICaseUpdateService>(),
            Options.Create(new CaseDeletionOptions { Enabled = enabled }),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ILogger<DeleteCaseCommandHandler>>());

    [Fact]
    public async Task Deleting_is_refused_while_the_feature_is_closed()
    {
        var caseRepository = new Mock<ICaseRepository>();
        var handler = BuildHandler(enabled: false, caseRepository);

        var result = await handler.Handle(new DeleteCaseCommand(Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors!, error => error.Contains("DangerousOperations:CaseDeletion:Enabled"));
        caseRepository.Verify(
            r => r.DeleteCascadeAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Deleting_a_case_that_does_not_exist_fails_cleanly()
    {
        var caseRepository = new Mock<ICaseRepository>();
        caseRepository
            .Setup(r => r.DeleteCascadeAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CaseCascadeResult?)null);

        var handler = BuildHandler(enabled: true, caseRepository);

        var result = await handler.Handle(new DeleteCaseCommand(Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
    }
}
