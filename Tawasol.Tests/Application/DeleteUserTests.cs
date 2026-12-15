using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Users.Commands.DeleteUser;
using Tawasol.Application.Features.Users.Queries.GetUserDeletionPreview;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Application;

// أداة حذف المستخدم للتطوير: مقفولة افتراضياً، وممنوعة على الحكام وعلى نفسك،
// والحذف بيتم في ترانزاكشن واحدة والملفات بتتسجل في الطابور قبل الـ commit.
public class DeleteUserTests
{
    private static User NewUser(string name = "محمود يوسف") => new(name, "01000000000");

    private static UserDeletionPlan Plan(Guid userId) => new(
        userId, "مستخدم تجريبي",
        Cases: 2, CaseAttachments: 3, VerificationReports: 1,
        Donations: 4, DonationsOnOwnCases: 5, InKindDonations: 1,
        Notifications: 6, PointsTransactions: 10, RefreshTokens: 2,
        OtherCasesAffected: 1,
        FilePaths: new[] { "/uploads/identity/a.jpg", "/uploads/receipts/r.jpg", "/uploads/identity/a.jpg" });

    private sealed record Harness(
        DeleteUserCommandHandler Handler,
        Mock<IUserDeletionRepository> Deletion,
        Mock<IPendingFileDeletionRepository> Queue,
        Mock<IUnitOfWork> UnitOfWork,
        Mock<IFileCleanupService> Cleanup);

    private static Harness Build(
        User? target,
        bool enabled = true,
        string[]? roles = null,
        int hakimCount = 2,
        UserDeletionPlan? plan = null,
        bool deleteThrows = false)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(target);
        users.Setup(r => r.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync((roles ?? Array.Empty<string>()).ToList());
        users.Setup(r => r.CountInRoleAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(hakimCount);

        var deletion = new Mock<IUserDeletionRepository>();
        deletion.Setup(r => r.BuildPlanAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(plan);
        deletion.Setup(r => r.DeleteAsync(It.IsAny<UserDeletionPlan>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

        if (deleteThrows)
        {
            deletion.Setup(r => r.DeleteAsync(It.IsAny<UserDeletionPlan>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(new InvalidOperationException("DB down"));
        }

        var queue = new Mock<IPendingFileDeletionRepository>();
        queue.Setup(r => r.AddRangeAsync(It.IsAny<IEnumerable<PendingFileDeletion>>(), It.IsAny<CancellationToken>()))
             .Returns(Task.CompletedTask);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        unitOfWork.Setup(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var cleanup = new Mock<IFileCleanupService>();
        cleanup.Setup(c => c.ProcessPendingAsync(It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(new FileCleanupResult(2, 0));

        var handler = new DeleteUserCommandHandler(
            users.Object, deletion.Object, queue.Object, cleanup.Object,
            Options.Create(new UserDeletionOptions { Enabled = enabled }),
            unitOfWork.Object, Mock.Of<ICaseUpdateService>(), Mock.Of<ILogger<DeleteUserCommandHandler>>());

        return new Harness(handler, deletion, queue, unitOfWork, cleanup);
    }

    [Fact]
    public async Task Deleting_is_refused_while_the_feature_is_closed()
    {
        var target = NewUser();
        var h = Build(target, enabled: false, plan: Plan(target.Id));

        var result = await h.Handler.Handle(new DeleteUserCommand(target.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(DeleteUserCommandHandler.Disabled, result.Errors!);
        h.Deletion.Verify(r => r.DeleteAsync(It.IsAny<UserDeletionPlan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_hakim_cannot_delete_his_own_account()
    {
        var target = NewUser();
        var h = Build(target, plan: Plan(target.Id));

        var result = await h.Handler.Handle(new DeleteUserCommand(target.Id, target.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(DeleteUserCommandHandler.Self, result.Errors!);
    }

    [Fact]
    public async Task A_hakim_account_cannot_be_deleted()
    {
        var target = NewUser();
        var h = Build(target, roles: new[] { nameof(UserRole.Hakim) }, hakimCount: 2, plan: Plan(target.Id));

        var result = await h.Handler.Handle(new DeleteUserCommand(target.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(DeleteUserCommandHandler.IsHakim, result.Errors!);
    }

    [Fact]
    public async Task The_last_hakim_cannot_be_deleted()
    {
        var target = NewUser();
        var h = Build(target, roles: new[] { nameof(UserRole.Hakim) }, hakimCount: 1, plan: Plan(target.Id));

        var result = await h.Handler.Handle(new DeleteUserCommand(target.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(DeleteUserCommandHandler.LastHakim, result.Errors!);
    }

    [Fact]
    public async Task A_missing_user_is_a_clean_failure()
    {
        var h = Build(target: null);

        var result = await h.Handler.Handle(new DeleteUserCommand(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(DeleteUserCommandHandler.UserNotFound, result.Errors!);
    }

    [Fact]
    public async Task A_successful_delete_queues_the_files_and_commits_once()
    {
        var target = NewUser();
        var h = Build(target, plan: Plan(target.Id));

        var result = await h.Handler.Handle(new DeleteUserCommand(target.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);

        // ملفين مميزين بس (المسار المكرر بيتشال)
        h.Queue.Verify(r => r.AddRangeAsync(
            It.Is<IEnumerable<PendingFileDeletion>>(items => items.Count() == 2),
            It.IsAny<CancellationToken>()), Times.Once);

        h.UnitOfWork.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        h.Cleanup.Verify(c => c.ProcessPendingAsync(It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(2, result.Data!.FilesQueued);
        Assert.Equal(9, result.Data!.Donations);           // 4 + 5
        Assert.Equal(1, result.Data!.OtherCasesRecalculated);
    }

    [Fact]
    public async Task A_failed_delete_rolls_back_and_queues_nothing()
    {
        var target = NewUser();
        var h = Build(target, plan: Plan(target.Id), deleteThrows: true);

        var result = await h.Handler.Handle(new DeleteUserCommand(target.Id, Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(DeleteUserCommandHandler.Failed, result.Errors!);
        h.UnitOfWork.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        h.UnitOfWork.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        h.Queue.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<PendingFileDeletion>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task The_preview_reports_the_numbers_without_deleting_anything()
    {
        var target = NewUser();
        var deletion = new Mock<IUserDeletionRepository>();
        deletion.Setup(r => r.BuildPlanAsync(target.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Plan(target.Id));

        var handler = new GetUserDeletionPreviewQueryHandler(deletion.Object);

        var result = await handler.Handle(new GetUserDeletionPreviewQuery(target.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Data!.Cases);
        Assert.Equal(9, result.Data!.Donations + result.Data!.DonationsOnOwnCases);
        Assert.Equal(2, result.Data!.FilesToDelete); // مسارين مميزين بعد إزالة التكرار
        deletion.Verify(r => r.DeleteAsync(It.IsAny<UserDeletionPlan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task The_preview_of_a_missing_user_fails_cleanly()
    {
        var deletion = new Mock<IUserDeletionRepository>();
        deletion.Setup(r => r.BuildPlanAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((UserDeletionPlan?)null);

        var handler = new GetUserDeletionPreviewQueryHandler(deletion.Object);

        var result = await handler.Handle(new GetUserDeletionPreviewQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(GetUserDeletionPreviewQueryHandler.UserNotFound, result.Errors!);
    }
}
