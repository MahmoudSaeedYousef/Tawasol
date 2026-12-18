using AutoMapper;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Queries.GetResearcherTasks;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// مهام الباحث: الحالات اللي الحكيم طلب بحثها (NeedsResearch) هي اللي
// تظهر في «مهامي»، مش Pending. والحالة المعلّقة على تأكيد هوية صاحبها
// لو الحكيم طلب بحثها صراحة تبقى مهمة باحث، وإلا تظهر عند الحكيم في
// «قيد البحث» و«مهامي» عند الباحث فاضية.
public class ResearcherTasksTests
{
    private static Case CaseIn(CaseStatus status, bool heldForIdentity = false)
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        if (status != CaseStatus.Pending)
            @case.TransitionTo(status);
        if (heldForIdentity)
            @case.HoldForIdentity();
        return @case;
    }

    [Fact]
    public async Task Researcher_tasks_are_the_cases_whose_research_was_requested()
    {
        var requested = CaseIn(CaseStatus.NeedsResearch);
        var requestedButHeld = CaseIn(CaseStatus.NeedsResearch, heldForIdentity: true);

        CaseStatus? queriedStatus = null;
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetCasesByStatusAsync(It.IsAny<CaseStatus>(), It.IsAny<CancellationToken>()))
            .Callback<CaseStatus, CancellationToken>((status, _) => queriedStatus = status)
            .ReturnsAsync(new List<Case> { requested, requestedButHeld });

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User>());

        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<CaseResponseDto>(It.IsAny<Case>()))
            .Returns((Case c) => new CaseResponseDto { Id = c.Id });

        var handler = new GetResearcherTasksQueryHandler(cases.Object, users.Object, mapper.Object);
        var result = await handler.Handle(new GetResearcherTasksQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(CaseStatus.NeedsResearch, queriedStatus);
        Assert.Equal(
            new[] { requested.Id, requestedButHeld.Id },
            result.Data!.Select(c => c.Id).ToArray());
    }

    [Fact]
    public void A_researcher_sees_a_held_case_only_once_its_research_is_requested()
    {
        var researcherId = Guid.NewGuid();

        Assert.True(CaseAccess.CanView(
            CaseIn(CaseStatus.NeedsResearch, heldForIdentity: true),
            researcherId, CaseAccess.ResearcherRole));

        // قبل طلب البحث وبعده الحجب زي ما هو: صاحبها والحكيم بس.
        Assert.False(CaseAccess.CanView(
            CaseIn(CaseStatus.Pending, heldForIdentity: true),
            researcherId, CaseAccess.ResearcherRole));
        Assert.False(CaseAccess.CanView(
            CaseIn(CaseStatus.NeedsResearch, heldForIdentity: true),
            Guid.NewGuid(), null));
    }
}
