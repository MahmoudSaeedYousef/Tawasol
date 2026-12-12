using AutoMapper;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Queries.GetCaseById;
using Tawasol.Application.Mappings;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// كارت الحالة عند الحكيم بيعرض حالة هوية صاحبها عشان يراجع الهوية قبل القرار.
// الحقل ده للحكيم بس، ومابيتسرّبش لأي مشاهد تاني.
public class CaseCreatorIdentityStatusTests
{
    private static readonly IMapper Mapper =
        new MapperConfiguration(cfg => cfg.AddProfile<CaseMappingProfile>()).CreateMapper();

    private static Case PublishedCase(Guid owner, bool holdForIdentity = false)
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, owner);
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);

        if (holdForIdentity) @case.HoldForIdentity();

        return @case;
    }

    private static User OwnerWithPendingIdentity(out Guid ownerId)
    {
        var user = new User("محمود يوسف", "01000000000");
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        ownerId = user.Id;
        return user;
    }

    private static GetCaseByIdQueryHandler Build(Case @case, User owner)
    {
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(owner);
        users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<User>());

        return new GetCaseByIdQueryHandler(cases.Object, users.Object, Mapper);
    }

    [Fact]
    public async Task The_hakim_sees_the_creator_identity_status()
    {
        var owner = OwnerWithPendingIdentity(out var ownerId);
        var handler = Build(PublishedCase(ownerId, holdForIdentity: true), owner);

        var result = await handler.Handle(
            new GetCaseByIdQuery(ownerId, Guid.NewGuid(), CaseAccess.HakimRole), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(nameof(UserIdentityStatus.Pending), result.Data!.CreatorIdentityStatus);
        Assert.Equal(ownerId, result.Data!.CreatedBy);
    }

    [Fact]
    public async Task A_visitor_does_not_get_the_creator_identity_status()
    {
        var owner = OwnerWithPendingIdentity(out var ownerId);
        var handler = Build(PublishedCase(ownerId), owner);

        var result = await handler.Handle(
            new GetCaseByIdQuery(ownerId, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Data!.CreatorIdentityStatus);
    }

    [Fact]
    public async Task The_owner_does_not_get_his_own_identity_status_through_the_case()
    {
        var owner = OwnerWithPendingIdentity(out var ownerId);
        var handler = Build(PublishedCase(ownerId), owner);

        var result = await handler.Handle(
            new GetCaseByIdQuery(ownerId, ownerId, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Data!.CreatorIdentityStatus);
    }

    [Fact]
    public void Publishing_a_held_case_does_not_make_it_public()
    {
        var ownerId = Guid.NewGuid();
        var @case = PublishedCase(ownerId, holdForIdentity: true);

        // الحكيم نشرها (مرحلتها Published) وهي مستنية الهوية: لسه مخفية عن الناس
        Assert.Equal(CaseStatus.Published, @case.Status);
        Assert.False(CaseAccess.CanView(@case, Guid.NewGuid(), null));
        Assert.True(CaseAccess.CanView(@case, ownerId, null));
        Assert.True(CaseAccess.CanView(@case, Guid.NewGuid(), CaseAccess.HakimRole));
    }
}
