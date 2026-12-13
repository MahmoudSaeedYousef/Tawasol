using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Persistence;

// فلتر «حالاتي»: بيستخدم صاحب الحالة الموجود أصلاً (Case.CreatedBy) وبيشتغل
// مع الفلاتر التانية من غير ما يغيّرها.
public class CaseOnlyMineTests
{
    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tawasol-onlymine-tests-{Guid.NewGuid()}")
            .Options);

    private static Case CaseFor(Guid owner, string title, CaseStatus status)
    {
        var @case = new Case(title, "وصف", null, 100m, CaseItemType.Monetary, owner);

        if (status is CaseStatus.NeedsResearch or CaseStatus.Researched)
            @case.TransitionTo(CaseStatus.NeedsResearch);

        if (status is CaseStatus.Researched or CaseStatus.Published)
            @case.TransitionTo(CaseStatus.Researched);

        if (status is CaseStatus.Published)
            @case.TransitionTo(CaseStatus.Published);

        return @case;
    }

    private static async Task<(AppDbContext Context, Guid Me, Guid Other)> SeededContextAsync()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();

        var context = NewContext();
        context.Cases.AddRange(
            CaseFor(me, "حالتي المنشورة", CaseStatus.Published),
            CaseFor(me, "حالتي اللي لسه في البحث", CaseStatus.NeedsResearch),
            CaseFor(other, "حالة حد تاني", CaseStatus.Published));
        await context.SaveChangesAsync();

        return (context, me, other);
    }

    [Fact]
    public async Task Only_mine_returns_my_cases_in_every_status_and_nothing_else()
    {
        var (context, me, _) = await SeededContextAsync();
        await using var _ctx = context;
        var repository = new CaseRepository(context);

        // نفس اللي الـendpoint بيعمله: ownerId = المستخدم الحالي، ومفيش statuses
        var result = await repository.GetCasesPagedAsync(
            [], null, null, null, 1, 20, me, me, null);

        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Cases, c => Assert.Equal(me, c.CreatedBy));
    }

    [Fact]
    public async Task Only_mine_still_respects_the_other_filters()
    {
        var (context, me, _) = await SeededContextAsync();
        await using var _ctx = context;
        var repository = new CaseRepository(context);

        var published = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, me, me, null);

        var searched = await repository.GetCasesPagedAsync(
            [], "البحث", null, null, 1, 20, me, me, null);

        Assert.Single(published.Cases);
        Assert.Equal("حالتي المنشورة", published.Cases.Single().Title);
        Assert.Single(searched.Cases);
        Assert.Equal("حالتي اللي لسه في البحث", searched.Cases.Single().Title);
    }

    [Fact]
    public async Task Without_only_mine_the_list_stays_as_it_is_today()
    {
        var (context, me, _) = await SeededContextAsync();
        await using var _ctx = context;
        var repository = new CaseRepository(context);

        // من غير ownerId: نفس السلوك القديم، المنشور بس للمستخدم العادي
        var result = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, null, me, null);

        Assert.Equal(2, result.TotalCount);
    }
}
