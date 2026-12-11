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

    [Fact]
    public async Task A_pending_financial_donation_blocks_a_second_request_on_the_same_case()
    {
        await using var context = NewContext();

        var donorId = Guid.NewGuid();
        var caseId = Guid.NewGuid();
        var repository = new DonationRepository(context);

        Assert.False(await repository.HasPendingDonationOnCaseAsync(donorId, caseId));

        var pending = Donation.CreateFinancial(donorId, 100m, proofPictureUrl: null, caseId: caseId);
        context.Donations.Add(pending);
        await context.SaveChangesAsync();

        Assert.True(await repository.HasPendingDonationOnCaseAsync(donorId, caseId));

        // بعد ما التبرع يتعتمد، طلب جديد بقى مسموح
        pending.Status = DonationStatus.Verified;
        await context.SaveChangesAsync();

        Assert.False(await repository.HasPendingDonationOnCaseAsync(donorId, caseId));
    }

    [Fact]
    public async Task A_pending_pledge_blocks_a_second_request_on_the_same_case()
    {
        await using var context = NewContext();

        var donorId = Guid.NewGuid();
        var @case = PublishedCase("حالة");
        context.Cases.Add(@case);

        var item = new CaseItem(@case.Id, "بطاطين", "وصف", CaseItemType.PhysicalItem, 10);
        context.CaseItems.Add(item);
        await context.SaveChangesAsync();

        var repository = new InKindDonationRepository(context);

        Assert.False(await repository.HasPendingPledgeOnCaseAsync(donorId, @case.Id));

        context.InKindDonations.Add(new InKindDonation(donorId, item.Id, ItemCondition.New, 2));
        await context.SaveChangesAsync();

        Assert.True(await repository.HasPendingPledgeOnCaseAsync(donorId, @case.Id));
    }
}
