using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;
using Xunit;

namespace Tawasol.Tests.Persistence;

// السيرفر وقف عند الإقلاع لأن الموديل اختلف عن الـsnapshot
// (PendingModelChangesWarning في MigrateAsync) بسبب دقة PledgedAmount
// الناقصة في الإعدادات. الاختبار ده بيمنع رجوع أي اختلاف من النوع ده.
public class ModelSnapshotSyncTests
{
    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=tawasol-model-check;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);

    [Fact]
    public void PledgedAmount_HasPrecision18Scale2()
    {
        using var context = NewContext();

        var property = context.Model
            .FindEntityType(typeof(Case))!
            .FindProperty(nameof(Case.PledgedAmount))!;

        Assert.Equal(18, property.GetPrecision());
        Assert.Equal(2, property.GetScale());
        Assert.Equal("decimal(18,2)", property.GetColumnType());
    }

    [Fact]
    public void Model_HasNoPendingChangesAgainstSnapshot()
    {
        using var context = NewContext();

        var snapshotModel = context.GetService<IModelRuntimeInitializer>()
            .Initialize(((IMutableModel)context.GetService<IMigrationsAssembly>()
                .ModelSnapshot!.Model).FinalizeModel());
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;
        var differences = context.GetService<IMigrationsModelDiffer>()
            .GetDifferences(
                snapshotModel.GetRelationalModel(),
                designTimeModel.GetRelationalModel());

        Assert.True(
            differences.Count == 0,
            string.Join("\n", differences.Select(d =>
                d.GetType().Name + ": " + string.Join(", ",
                    d.GetType().GetProperties()
                        .Where(pr => pr.GetIndexParameters().Length == 0)
                        .Select(pr => pr.Name + "=" + (pr.GetValue(d) is System.Collections.IEnumerable e && pr.GetValue(d) is not string
                            ? string.Join("|", e.Cast<object>())
                            : pr.GetValue(d)))))));
    }
}
