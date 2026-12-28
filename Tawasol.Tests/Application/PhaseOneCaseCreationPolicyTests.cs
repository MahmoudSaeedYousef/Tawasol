using AutoMapper;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// قاعدة المرحلة الأولى (قرار 2026-12-27): إنشاء حالة لفريق
// اللجنة بس (باحث/حكيم). المستخدم العادي والمنتظر واللي مالوش
// دور بيترفضوا قبل أي حفظ أو رفع ملفات، والباحث والحكيم يعدّوا
// لباقي البوابات زي ما هي.
public class PhaseOneCaseCreationPolicyTests
{
    // ---------- السياسة نفسها ----------

    [Theory]
    [InlineData("Researcher")]
    [InlineData("Hakim")]
    public void Staff_roles_pass_the_gate(string role)
    {
        Assert.Null(PhaseOneCaseCreationPolicy.Block([role]));
    }

    [Theory]
    [InlineData("GeneralUser")]
    [InlineData("")]
    public void Non_staff_roles_are_blocked(string role)
    {
        var block = PhaseOneCaseCreationPolicy.Block([role]);

        Assert.NotNull(block);
        Assert.Equal(PhaseOneCaseCreationPolicy.Code, block!.Value.Code);
        Assert.Equal(PhaseOneCaseCreationPolicy.Message, block.Value.Message);
    }

    [Fact]
    public void No_roles_at_all_is_blocked()
    {
        Assert.NotNull(PhaseOneCaseCreationPolicy.Block([]));
    }

    // ---------- الـhandler: الرفض قبل الحفظ والرفع ----------

    private sealed record Harness(
        CreateCaseCommandHandler Handler,
        Mock<ICaseRepository> Cases,
        Mock<IFileService> Files,
        User User);

    private static Harness Build(User user, params string[] roles)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(user);
        users.Setup(r => r.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(roles.ToList());

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()))
             .Returns(Task.CompletedTask);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<CaseResponseDto>(It.IsAny<object>())).Returns(new CaseResponseDto());

        var files = new Mock<IFileService>();

        var handler = new CreateCaseCommandHandler(
            cases.Object, unitOfWork.Object, mapper.Object, files.Object,
            Mock.Of<ICaseUpdateService>(), users.Object);

        return new Harness(handler, cases, files, user);
    }

    private static CreateCaseCommand Command(Guid userId) => new()
    {
        Title = "عملية قلب مفتوح",
        Description = "وصف",
        TargetAmount = 10_000m,
        CaseType = CaseItemType.Monetary,
        CreatedBy = userId,
        BeneficiaryContact = "01000000000",
        BeneficiaryAddress = "زاوية البقلي",
        ConsentAcknowledged = true
    };

    private static void AssertNothingSaved(Harness harness)
    {
        harness.Cases.Verify(
            r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Never);
        harness.Files.Verify(
            f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task An_approved_general_user_is_refused_with_the_phase_one_message()
    {
        // حتى المعتمد وموثق الهوية: المرحلة الأولى للجنة بس
        var user = new User("مستخدم عادي", "01000000000");
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        user.ReviewIdentity(true, null, Guid.NewGuid(), DateTime.UtcNow);
        var harness = Build(user, nameof(UserRole.GeneralUser));

        var result = await harness.Handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(PhaseOneCaseCreationPolicy.Code, result.Errors!);
        Assert.Equal(PhaseOneCaseCreationPolicy.Message, result.Message);
        AssertNothingSaved(harness);
    }

    [Fact]
    public async Task A_pending_registration_account_is_refused_by_the_phase_one_gate()
    {
        var user = new User("منتظر الاعتماد", "01000000000");
        user.MarkRegistrationPending();
        var harness = Build(user, nameof(UserRole.GeneralUser));

        var result = await harness.Handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(PhaseOneCaseCreationPolicy.Code, result.Errors!);
        AssertNothingSaved(harness);
    }

    [Fact]
    public async Task A_user_without_any_role_is_refused()
    {
        var user = new User("من غير دور", "01000000000");
        var harness = Build(user);

        var result = await harness.Handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(PhaseOneCaseCreationPolicy.Code, result.Errors!);
        AssertNothingSaved(harness);
    }

    [Theory]
    [InlineData(nameof(UserRole.Researcher))]
    [InlineData(nameof(UserRole.Hakim))]
    public async Task Staff_can_still_create_a_case(string role)
    {
        var user = new User("من فريق اللجنة", "01000000000");
        var harness = Build(user, role);

        var result = await harness.Handler.Handle(Command(user.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        harness.Cases.Verify(
            r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
