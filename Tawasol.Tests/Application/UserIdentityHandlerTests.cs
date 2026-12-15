using Microsoft.Extensions.Logging;
using Moq;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Users.Commands.ReviewIdentity;
using Tawasol.Application.Features.Users.Commands.SubmitIdentity;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// رفع صورة البطاقة ومراجعتها: الملف بيتحفظ في مجلد identity بعد فحص البصمة،
// والحالة بتتحرك من الدومين. أي رفع في وقت غلط بيترفض قبل ما يتحفظ أي ملف.
public class UserIdentityHandlerTests
{
    private static User NewUser() => new("محمود يوسف", "01000000000");

    // الريبو بيرجع الحالات المستنية تأكيد الهوية؛ في اختبارات المراجعة مفيش حالات
    private static ICaseRepository CasesReturning(params Case[] cases)
    {
        var mock = new Mock<ICaseRepository>();
        mock.Setup(r => r.GetAwaitingIdentityByCreatorAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cases.ToList());
        return mock.Object;
    }

    private sealed record Harness(
        SubmitIdentityCommandHandler Submit,
        Mock<IUserRepository> Users,
        Mock<IFileService> Files);

    private static Harness Build(User user, string savedContentType = "image/jpeg")
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(user);

        var files = new Mock<IFileService>();
        files.Setup(f => f.SaveSniffedFileAsync(
                 It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new SavedFile("/uploads/identity/new.jpg", savedContentType));

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        return new Harness(
            new SubmitIdentityCommandHandler(users.Object, files.Object, unitOfWork.Object, Mock.Of<ICaseUpdateService>()),
            users, files);
    }

    private static FileModel Image() => new(new MemoryStream(new byte[] { 1, 2, 3 }), "card.jpg", "application/octet-stream");

    [Fact]
    public async Task Submitting_a_card_image_puts_the_user_under_review()
    {
        var user = NewUser();
        var h = Build(user);

        var result = await h.Submit.Handle(new SubmitIdentityCommand(user.Id, Image()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(nameof(UserIdentityStatus.Pending), result.Data!.IdentityStatus);
        Assert.Equal("/uploads/identity/new.jpg", user.IdentityImageUrl);
        Assert.Equal("image/jpeg", user.IdentityImageContentType);

        // مجلد خاص لصور البطاقات، مش receipts ولا cases
        h.Files.Verify(f => f.SaveSniffedFileAsync(
            It.IsAny<Stream>(), "card.jpg", SubmitIdentityCommandHandler.IdentityFolder, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_user_under_review_cannot_upload_again_and_no_file_is_saved()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/old.jpg", "image/jpeg", DateTime.UtcNow);
        var h = Build(user);

        var result = await h.Submit.Handle(new SubmitIdentityCommand(user.Id, Image()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(SubmitIdentityCommandHandler.UnderReview, result.Errors!);
        h.Files.Verify(f => f.SaveSniffedFileAsync(
            It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_verified_user_cannot_upload_again()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/old.jpg", "image/jpeg", DateTime.UtcNow);
        user.ReviewIdentity(true, null, Guid.NewGuid(), DateTime.UtcNow);
        var h = Build(user);

        var result = await h.Submit.Handle(new SubmitIdentityCommand(user.Id, Image()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(SubmitIdentityCommandHandler.AlreadyVerified, result.Errors!);
    }

    [Fact]
    public async Task A_rejected_user_can_upload_a_new_image_and_the_old_file_is_removed()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/old.jpg", "image/jpeg", DateTime.UtcNow);
        user.ReviewIdentity(false, "مش واضحة", Guid.NewGuid(), DateTime.UtcNow);
        var h = Build(user);

        var result = await h.Submit.Handle(new SubmitIdentityCommand(user.Id, Image()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(UserIdentityStatus.Pending, user.IdentityStatus);
        Assert.Null(user.IdentityRejectedReason);
        h.Files.Verify(f => f.DeleteFile("/uploads/identity/old.jpg"), Times.Once);
    }

    [Fact]
    public async Task A_pdf_is_refused_because_the_card_must_be_an_image()
    {
        var user = NewUser();
        var h = Build(user, savedContentType: "application/pdf");

        var result = await h.Submit.Handle(new SubmitIdentityCommand(user.Id, Image()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(SubmitIdentityCommandHandler.NotAnImage, result.Errors!);
        Assert.Equal(UserIdentityStatus.NotSubmitted, user.IdentityStatus);
        // الملف اللي اتحفظ بالغلط بيتشال، مايتسابش ملف يتيم
        h.Files.Verify(f => f.DeleteFile("/uploads/identity/new.jpg"), Times.Once);
    }

    [Fact]
    public async Task The_hakim_approval_verifies_the_user()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var pendingDeletions = new Mock<IPendingFileDeletionRepository>();
        var cleanup = new Mock<IFileCleanupService>();
        cleanup.Setup(c => c.ProcessPendingAsync(It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new FileCleanupResult(1, 0));

        var handler = new ReviewIdentityCommandHandler(users.Object, CasesReturning(), pendingDeletions.Object, cleanup.Object,
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(), unitOfWork.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<ReviewIdentityCommandHandler>>());
        var reviewer = Guid.NewGuid();

        var result = await handler.Handle(new ReviewIdentityCommand(user.Id, true, null, reviewer), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(nameof(UserIdentityStatus.Verified), result.Data!.IdentityStatus);
        Assert.Equal(reviewer, user.IdentityReviewedBy);

        // الاعتماد بيحذف صورة البطاقة: المرجع اتمسح من المستخدم، والملف دخل
        // طابور الحذف في نفس الحفظ واتنفذ الحذف بعد الحفظ على طول
        Assert.Null(user.IdentityImageUrl);
        Assert.Null(user.IdentityImageContentType);
        pendingDeletions.Verify(r => r.AddRangeAsync(
            It.Is<IEnumerable<PendingFileDeletion>>(items =>
                items.Count() == 1 && items.Single().FilePath == "/uploads/identity/a.jpg"),
            It.IsAny<CancellationToken>()), Times.Once);
        cleanup.Verify(c => c.ProcessPendingAsync(
            It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Approval_still_succeeds_if_deleting_the_file_fails_now()
    {
        // حذف الملف الفوري لو فشل، صف الطابور بيفضل والجوب بيعيد المحاولة،
        // فاعتماد الحكيم نفسه مايقعش بسبب التخزين
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var pendingDeletions = new Mock<IPendingFileDeletionRepository>();
        var cleanup = new Mock<IFileCleanupService>();
        cleanup.Setup(c => c.ProcessPendingAsync(It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
               .ThrowsAsync(new IOException("storage down"));

        var handler = new ReviewIdentityCommandHandler(users.Object, CasesReturning(), pendingDeletions.Object, cleanup.Object,
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(), unitOfWork.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<ReviewIdentityCommandHandler>>());

        var result = await handler.Handle(
            new ReviewIdentityCommand(user.Id, true, null, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(UserIdentityStatus.Verified, user.IdentityStatus);
        Assert.Null(user.IdentityImageUrl);
        pendingDeletions.Verify(r => r.AddRangeAsync(
            It.IsAny<IEnumerable<PendingFileDeletion>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_hakim_can_reject_with_a_reason()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var pendingDeletions = new Mock<IPendingFileDeletionRepository>();
        var cleanup = new Mock<IFileCleanupService>();

        var handler = new ReviewIdentityCommandHandler(users.Object, CasesReturning(), pendingDeletions.Object, cleanup.Object,
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(), unitOfWork.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<ReviewIdentityCommandHandler>>());

        var result = await handler.Handle(
            new ReviewIdentityCommand(user.Id, false, "الصورة مش واضحة", Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(nameof(UserIdentityStatus.Rejected), result.Data!.IdentityStatus);
        Assert.Equal("الصورة مش واضحة", result.Data!.RejectedReason);

        // الرفض مايحذفش الصورة: بتفضل مربوطة لحد إعادة الرفع، ومفيش حذف بيتنفذ
        Assert.Equal("/uploads/identity/a.jpg", user.IdentityImageUrl);
        pendingDeletions.Verify(r => r.AddRangeAsync(
            It.IsAny<IEnumerable<PendingFileDeletion>>(), It.IsAny<CancellationToken>()), Times.Never);
        cleanup.Verify(c => c.ProcessPendingAsync(
            It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_user_with_no_pending_image_cannot_be_reviewed()
    {
        var user = NewUser();

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new ReviewIdentityCommandHandler(users.Object, CasesReturning(), Mock.Of<IPendingFileDeletionRepository>(), Mock.Of<IFileCleanupService>(),
            Mock.Of<INotificationRepository>(), Mock.Of<ISmartNotificationService>(), unitOfWork.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<ReviewIdentityCommandHandler>>());

        var result = await handler.Handle(
            new ReviewIdentityCommand(user.Id, true, null, Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(ReviewIdentityCommandHandler.NotPending, result.Errors!);
    }
}
