using AutoMapper;
using Moq;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// بوابة الهوية: إرسال حالة محتاج هوية مؤكدة من الحكيم.
// الحكيم مستثنى لأنه هو المراجع نفسه.
public class CreateCaseIdentityGateTests
{
    private static User NewUser() => new("محمود يوسف", "01000000000");

    private static (CreateCaseCommandHandler handler, Mock<ICaseRepository> cases) Build(
        User user, params string[] roles)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);
        users.Setup(r => r.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(roles.ToList());

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var files = new Mock<IFileService>();
        var updates = new Mock<ICaseUpdateService>();
        updates.Setup(s => s.NotifyCaseCreatedAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>()))
            .Returns(Task.CompletedTask);

        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<CaseResponseDto>(It.IsAny<object>())).Returns(new CaseResponseDto());

        var handler = new CreateCaseCommandHandler(
            cases.Object, unitOfWork.Object, mapper.Object, files.Object, updates.Object, users.Object);

        return (handler, cases);
    }

    private static CreateCaseCommand Command(Guid userId) => new()
    {
        Title = "عملية قلب مفتوح",
        Description = "وصف",
        TargetAmount = 10_000m,
        CaseType = CaseItemType.Monetary,
        CreatedBy = userId
    };

    [Fact]
    public async Task A_user_who_never_submitted_an_identity_cannot_send_a_case()
    {
        var user = NewUser();
        var (handler, cases) = Build(user, nameof(UserRole.GeneralUser));

        var result = await handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CreateCaseCommandHandler.IdentityNotVerified, result.Errors!);
        cases.Verify(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_user_whose_identity_is_under_review_cannot_send_a_case()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        var (handler, cases) = Build(user, nameof(UserRole.Researcher));

        var result = await handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CreateCaseCommandHandler.IdentityNotVerified, result.Errors!);
        cases.Verify(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_rejected_user_cannot_send_a_case()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        user.ReviewIdentity(false, "الصورة مش واضحة", Guid.NewGuid(), DateTime.UtcNow);
        var (handler, cases) = Build(user, nameof(UserRole.GeneralUser));

        var result = await handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CreateCaseCommandHandler.IdentityNotVerified, result.Errors!);
    }

    [Fact]
    public async Task A_verified_user_can_send_a_case()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        user.ReviewIdentity(true, null, Guid.NewGuid(), DateTime.UtcNow);
        var (handler, cases) = Build(user, nameof(UserRole.GeneralUser));

        var result = await handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        cases.Verify(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_hakim_is_not_blocked_by_his_own_identity_status()
    {
        var hakim = NewUser();
        var (handler, cases) = Build(hakim, nameof(UserRole.Hakim));

        var result = await handler.Handle(Command(hakim.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        cases.Verify(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
