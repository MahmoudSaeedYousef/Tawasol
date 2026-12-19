using System.Linq.Expressions;
using System.Reflection;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Features.Donations.Queries.GetAdminPledges;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// صف «التعهدات» في الإدارة: كل التعهدات العينية بحالاتها، الأحدث أولاً،
// بفلتر حالة اختياري، والحكيم بس اللي يوصلها.
public class AdminPledgesTests
{
    private static readonly Guid HakimId = Guid.NewGuid();

    private static InKindDonation Pledge(
        Guid donorId,
        Guid caseItemId,
        string referenceCode,
        DateTime createdAt,
        int quantity = 1,
        bool isAnonymous = false)
    {
        var pledge = new InKindDonation(
            donorId, caseItemId, ItemCondition.Used, quantity,
            evidencePhotoUrl: "evidence.jpg",
            isAnonymous: isAnonymous,
            referenceCode: referenceCode);
        SetCreatedAt(pledge, createdAt);
        return pledge;
    }

    private static void SetCreatedAt(InKindDonation pledge, DateTime createdAt) =>
        typeof(InKindDonation)
            .GetProperty(nameof(InKindDonation.CreatedAt), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(pledge, createdAt);

    private static GetAdminPledgesQueryHandler BuildHandler(
        List<InKindDonation> pledges,
        List<User>? users = null,
        CaseItem? item = null,
        Case? @case = null,
        string[]? roles = null)
    {
        var inKindRepository = new Mock<IInKindDonationRepository>();
        inKindRepository
            .Setup(r => r.GetAllAsync(
                It.IsAny<Expression<Func<InKindDonation, bool>>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(pledges);

        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(r => r.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(roles ?? [CaseAccess.HakimRole]);
        userRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(users ?? []);

        var caseItemRepository = new Mock<ICaseItemRepository>();
        if (item is not null)
        {
            caseItemRepository
                .Setup(r => r.GetByIdAsync(item.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(item);
        }

        var caseRepository = new Mock<ICaseRepository>();
        if (@case is not null)
        {
            caseRepository
                .Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(@case);
        }

        return new GetAdminPledgesQueryHandler(
            inKindRepository.Object,
            caseItemRepository.Object,
            caseRepository.Object,
            userRepository.Object);
    }

    [Fact]
    public async Task All_pledges_come_back_newest_first_with_every_status()
    {
        var donor = new User("أحمد المتعهد", "01000000011");
        var @case = new Case("حالة أثاث", "وصف", null, 5000m, CaseItemType.PhysicalItem, Guid.NewGuid());
        var item = new CaseItem(@case.Id, "سرير", "وصف", CaseItemType.PhysicalItem, 10);
        var day = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        var pending = Pledge(donor.Id, item.Id, "AAAA22", day);
        var verified = Pledge(donor.Id, item.Id, "BBBB33", day.AddDays(1), quantity: 2);
        verified.Verify();
        var proofAt = day.AddDays(1).AddHours(3);
        verified.SubmitProof(donor.Id, "proof.jpg", proofAt);
        var delivered = Pledge(donor.Id, item.Id, "CCCC44", day.AddDays(2));
        delivered.Verify();
        delivered.MarkAsDelivered("delivery.jpg");
        var rejected = Pledge(donor.Id, item.Id, "DDDD55", day.AddDays(3), isAnonymous: true);
        rejected.Reject("الحالة مش مناسبة");
        var cancelled = Pledge(donor.Id, item.Id, "EEEE66", day.AddDays(4));
        cancelled.Status = DonationStatus.Cancelled;

        var handler = BuildHandler(
            [pending, verified, delivered, rejected, cancelled], [donor], item, @case);

        var result = await handler.Handle(
            new GetAdminPledgesQuery(HakimId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { "Cancelled", "Rejected", "Delivered", "Verified", "Pending" },
            result.Data!.Select(p => p.Status));

        var newest = result.Data[0];
        Assert.Equal(cancelled.Id, newest.Id);
        Assert.Equal("EEEE66", newest.ReferenceCode);
        Assert.Equal(@case.Id, newest.CaseId);
        Assert.Equal(item.Id, newest.CaseItemId);
        Assert.Equal("حالة أثاث", newest.CaseTitle);
        Assert.Equal("سرير", newest.ItemName);
        Assert.Equal("Used", newest.Condition);
        Assert.Equal("evidence.jpg", newest.EvidencePhotoUrl);
        Assert.Equal(donor.Id, newest.DonorId);
        Assert.Equal("أحمد المتعهد", newest.DonorName);
        Assert.False(newest.IsAnonymous);
        Assert.Equal(day.AddDays(4), newest.CreatedAt);

        var rejectedDto = result.Data[1];
        Assert.True(rejectedDto.IsAnonymous);
        Assert.Equal("الحالة مش مناسبة", rejectedDto.RejectionReason);

        var verifiedDto = result.Data[3];
        Assert.Equal(2, verifiedDto.Quantity);
        Assert.Equal("proof.jpg", verifiedDto.ProofPhotoUrl);
        Assert.Equal(proofAt, verifiedDto.ProofSubmittedAt);
        Assert.NotNull(verifiedDto.ProofDeadline);
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Verified")]
    [InlineData("Delivered")]
    [InlineData("Rejected")]
    [InlineData("Cancelled")]
    [InlineData("pending")]
    public async Task The_status_filter_returns_only_that_status(string status)
    {
        var donor = new User("سارة", "01000000012");
        var @case = new Case("حالة ملابس", "وصف", null, 5000m, CaseItemType.PhysicalItem, Guid.NewGuid());
        var item = new CaseItem(@case.Id, "بطانية", "وصف", CaseItemType.PhysicalItem, 10);
        var day = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        var pending = Pledge(donor.Id, item.Id, "FFFF77", day);
        var verified = Pledge(donor.Id, item.Id, "GGGG88", day.AddHours(1));
        verified.Verify();
        var delivered = Pledge(donor.Id, item.Id, "HHHH99", day.AddHours(2));
        delivered.Verify();
        delivered.MarkAsDelivered("delivery.jpg");
        var rejected = Pledge(donor.Id, item.Id, "JJJJ22", day.AddHours(3));
        rejected.Reject();
        var cancelled = Pledge(donor.Id, item.Id, "KKKK33", day.AddHours(4));
        cancelled.Status = DonationStatus.Cancelled;

        var handler = BuildHandler(
            [pending, verified, delivered, rejected, cancelled], [donor], item, @case);

        var result = await handler.Handle(
            new GetAdminPledgesQuery(HakimId, status), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var only = Assert.Single(result.Data!);
        Assert.Equal(status, only.Status, ignoreCase: true);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("مش حالة")]
    [InlineData("AwaitingProof")]
    public async Task An_unknown_status_is_refused(string status)
    {
        var handler = BuildHandler([]);

        var result = await handler.Handle(
            new GetAdminPledgesQuery(HakimId, status), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.NotEmpty(result.Errors!);
    }

    [Fact]
    public async Task A_researcher_cannot_open_the_pledges_page()
    {
        var handler = BuildHandler([], roles: [CaseAccess.ResearcherRole]);

        var result = await handler.Handle(
            new GetAdminPledgesQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CaseAccess.ForbiddenError, result.Errors!);
    }

    [Fact]
    public async Task A_user_without_roles_cannot_open_the_pledges_page()
    {
        var handler = BuildHandler([], roles: []);

        var result = await handler.Handle(
            new GetAdminPledgesQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CaseAccess.ForbiddenError, result.Errors!);
    }
}
