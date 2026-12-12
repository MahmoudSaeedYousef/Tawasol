using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Cases.Commands.CloseCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// شاشة إقفال الحالة: الملاحظة بتتحفظ على الحالة، والصور بقت مرفقات بدل ما تترمي.
public class CloseCaseHandlerTests
{
    private static Case PublishedCase()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static CloseCaseCommandHandler BuildHandler(
        Case @case,
        Mock<IFileService> fileService,
        Mock<ICaseUpdateService> caseUpdateService)
    {
        var caseRepository = new Mock<ICaseRepository>();
        caseRepository
            .Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(@case);

        return new CloseCaseCommandHandler(
            caseRepository.Object,
            Mock.Of<IDonationRepository>(),
            Mock.Of<IUnitOfWork>(),
            fileService.Object,
            caseUpdateService.Object,
            Options.Create(new UploadsOptions()));
    }

    [Fact]
    public async Task Closing_saves_the_note_and_the_photos_as_attachments()
    {
        var @case = PublishedCase();

        var fileService = new Mock<IFileService>();
        fileService
            .Setup(s => s.SaveFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("/uploads/cases/close-proof.jpg");

        var caseUpdateService = new Mock<ICaseUpdateService>();
        var handler = BuildHandler(@case, fileService, caseUpdateService);

        var photo = new FileModel(new MemoryStream([1, 2, 3]), "close-proof.jpg", "image/jpeg");

        var result = await handler.Handle(
            new CloseCaseCommand(@case.Id, Guid.NewGuid(), "تم التسليم والملف اتقفل", [photo]),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(CaseStatus.Closed, @case.Status);
        Assert.Equal("تم التسليم والملف اتقفل", @case.CompletionNote);

        var attachment = Assert.Single(@case.Attachments);
        Assert.Equal("/uploads/cases/close-proof.jpg", attachment.FilePath);
        Assert.Equal("image/jpeg", attachment.FileType);

        caseUpdateService.Verify(s => s.NotifyCaseAttachmentAddedAsync(
            @case.Id,
            attachment.Id,
            "/uploads/cases/close-proof.jpg",
            "close-proof.jpg",
            "image/jpeg",
            It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task A_photo_with_a_foreign_type_is_refused_before_anything_is_saved()
    {
        var @case = PublishedCase();

        var fileService = new Mock<IFileService>();
        var handler = BuildHandler(@case, fileService, new Mock<ICaseUpdateService>());

        var photo = new FileModel(new MemoryStream([1, 2, 3]), "notes.txt", "text/plain");

        var result = await handler.Handle(
            new CloseCaseCommand(@case.Id, Guid.NewGuid(), "ملاحظة", [photo]),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Empty(@case.Attachments);
        Assert.NotEqual(CaseStatus.Closed, @case.Status);
        fileService.Verify(
            s => s.SaveFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
