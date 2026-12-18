using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Persistence;

// قواعد الاستعلام اللي بتعتمد على الداتابيز: بنشغلها على InMemory عشان نتحقق من
// الـ LINQ نفسه. أي حاجة بتعتمد على ExecuteDelete أو FromSql (زي قفل الصف أو
// الكاسكيد) مش قابلة للاختبار هنا ومحتاجة SQL Server.
public class CaseQueryRulesTests
{
    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tawasol-tests-{Guid.NewGuid()}")
            .Options);

    private static Case PublishedCase(string title)
    {
        var @case = new Case(title, "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Fact]
    public async Task A_paused_case_is_hidden_from_public_lists_and_visible_to_the_hakim()
    {
        await using var context = NewContext();

        var visible = PublishedCase("ظاهرة");
        var paused = PublishedCase("موقوفة");
        paused.SetPublishState(false);

        context.Cases.AddRange(visible, paused);
        await context.SaveChangesAsync();

        var repository = new CaseRepository(context);

        var publicList = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, null, null, "GeneralUser");

        var hakimList = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, null, null, "Hakim");

        Assert.Single(publicList.Cases);
        Assert.Equal(visible.Id, publicList.Cases.Single().Id);
        Assert.Equal(2, hakimList.TotalCount);
    }

    [Fact]
    public async Task Research_requested_cases_reach_the_researcher_list_like_the_hakim_queue()
    {
        await using var context = NewContext();

        // حالة بحث مطلوب عادية، وواحدة معلّقة على تأكيد هوية صاحبها:
        // الحكيم شايف الاتنين في «قيد البحث»، فلازم الباحث يشوفهم في
        // «مهامي» (نفس الاستعلام بفلتر NeedsResearch).
        var requested = new Case("مطلوب بحثها", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        requested.TransitionTo(CaseStatus.NeedsResearch);

        var requestedButHeld = new Case("معلّقة على الهوية", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        requestedButHeld.TransitionTo(CaseStatus.NeedsResearch);
        requestedButHeld.HoldForIdentity();

        context.Cases.AddRange(requested, requestedButHeld);
        await context.SaveChangesAsync();

        var repository = new CaseRepository(context);
        var researcherId = Guid.NewGuid();

        var researcherList = await repository.GetCasesPagedAsync(
            [CaseStatus.NeedsResearch], null, null, null, 1, 20, null, researcherId, "Researcher");

        var publicList = await repository.GetCasesPagedAsync(
            [CaseStatus.NeedsResearch], null, null, null, 1, 20, null, Guid.NewGuid(), "GeneralUser");

        Assert.Equal(2, researcherList.TotalCount);
        Assert.Equal(0, publicList.TotalCount);
    }

    [Fact]
    public async Task Village_stats_count_only_published_cases_and_their_items()
    {
        await using var context = NewContext();

        var visible = PublishedCase("ظاهرة");
        visible.AddContribution(100m); // بقت Fulfilled

        var paused = PublishedCase("موقوفة");
        paused.SetPublishState(false);
        paused.AddContribution(100m); // Fulfilled وهي موقوفة

        context.Cases.AddRange(visible, paused);

        var deliveredVisible = new CaseItem(visible.Id, "بطانية", "وصف", CaseItemType.PhysicalItem, 1);
        deliveredVisible.Pledge(1);
        deliveredVisible.Fulfill(1);

        var deliveredPaused = new CaseItem(paused.Id, "بطانية", "وصف", CaseItemType.PhysicalItem, 1);
        deliveredPaused.Pledge(1);
        deliveredPaused.Fulfill(1);

        context.CaseItems.AddRange(deliveredVisible, deliveredPaused);

        var donation = Donation.CreateFinancial(Guid.NewGuid(), 500m, proofPictureUrl: null, caseId: visible.Id);
        donation.Status = DonationStatus.Verified;
        context.Donations.Add(donation);

        await context.SaveChangesAsync();

        var repository = new CaseRepository(context);
        var stats = await repository.GetVillageStatsAsync(CancellationToken.None);

        Assert.Equal(1, stats.fulfilledCasesCount);
        Assert.Equal(1, stats.receivedItemCount);
        Assert.Equal(500m, stats.totalDonationAmount);
    }


}
