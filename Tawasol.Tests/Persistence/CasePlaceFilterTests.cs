using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Tawasol.Tests.Persistence;

// فلتر المكان في قايمة الحالات: بيشتغل مع الفلاتر الموجودة، والفاضي أو
// القيمة اللي مفيش ولا حالة بيها بيسيبوا القايمة زي ما هي.
public class CasePlaceFilterTests
{
    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tawasol-place-tests-{Guid.NewGuid()}")
            .Options);

    private static Case PublishedCase(string title, string? governorate = null, string? village = null)
    {
        var @case = new Case(title, "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.SetPlace(governorate, village);
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static async Task<AppDbContext> SeededContextAsync()
    {
        var context = NewContext();
        context.Cases.AddRange(
            PublishedCase("منوفية ١", "المنوفية", "منوف"),
            PublishedCase("منوفية ٢", "المنوفية", "الشهداء"),
            PublishedCase("قاهرية", "القاهرة", "المعادي"),
            PublishedCase("من غير مكان"));
        await context.SaveChangesAsync();
        return context;
    }

    [Fact]
    public async Task Filtering_by_governorate_returns_only_that_governorate()
    {
        await using var context = await SeededContextAsync();
        var repository = new CaseRepository(context);

        var result = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, null, null, "Hakim", null, "المنوفية");

        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Cases, c => Assert.Equal("المنوفية", c.Governorate));
    }

    [Fact]
    public async Task Filtering_by_governorate_and_village_together_narrows_the_list()
    {
        await using var context = await SeededContextAsync();
        var repository = new CaseRepository(context);

        var result = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, null, null, "Hakim", null, "المنوفية", "منوف");

        Assert.Single(result.Cases);
        Assert.Equal("منوفية ١", result.Cases.Single().Title);
    }

    [Fact]
    public async Task An_empty_or_unknown_place_leaves_the_list_as_it_is()
    {
        await using var context = await SeededContextAsync();
        var repository = new CaseRepository(context);

        var emptyPlace = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, null, null, "Hakim", null, "  ", "  ");

        // مكان لسه مفيش ولا حالة بيه (زي أول ما الحقل يتضاف): القايمة كاملة
        var unknownPlace = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], null, null, null, 1, 20, null, null, "Hakim", null, "أسوان", "إدفو");

        Assert.Equal(4, emptyPlace.TotalCount);
        Assert.Equal(4, unknownPlace.TotalCount);
    }

    [Fact]
    public async Task The_place_filter_still_works_with_the_search_and_status_filters()
    {
        await using var context = await SeededContextAsync();
        var repository = new CaseRepository(context);

        var result = await repository.GetCasesPagedAsync(
            [CaseStatus.Published], "منوفية", "0", null, 1, 20, null, null, "Hakim", null, "المنوفية");

        Assert.Equal(2, result.TotalCount);
    }
}
