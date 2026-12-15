using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence;
using Xunit;

namespace Tawasol.Tests.Persistence;

// السيرفر وقف عند الإقلاع لأن الموديل اختلف عن الـsnapshot
// (PendingModelChangesWarning في MigrateAsync): دقة PledgedAmount
// الناقصة في الإعدادات، وفهرس IX_Notifications_UserId الزيادة في
// الـsnapshot. الاختبار ده بيمنع رجوع أي اختلاف من النوع ده.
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

        // رسالة الفشل بتسمي الاختلافات بالحرف، عشان إصلاح الـsnapshot
        // ما يبقاش تخمين: كيانات وخصائص وفهارس وعلاقات من الناحيتين.
        var snapshotModel = context.GetService<IModelRuntimeInitializer>()
            .Initialize(context.GetService<IMigrationsAssembly>().ModelSnapshot!.Model);
        var differences = DescribeDifferences(snapshotModel, context.Model);

        Assert.True(differences.Count == 0,
            "Model differs from snapshot: " + string.Join(" | ", differences));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    private static List<string> DescribeDifferences(IReadOnlyModel snapshot, IReadOnlyModel current)
    {
        var differences = new List<string>();
        // الكيانات المملوكة (Location) اسمها بيختلف بين snapshot
        // والموديل الحي من غير ما يكون اختلاف مخطط فعلي
        var snapshotEntities = snapshot.GetEntityTypes()
            .Where(e => !e.Name.Contains('#'))
            .ToDictionary(e => e.Name);
        var currentEntities = current.GetEntityTypes()
            .Where(e => !e.Name.Contains('#')
                        && e.Name != "Tawasol.Domain.ValueObjects.Location")
            .ToDictionary(e => e.Name);

        foreach (var name in snapshotEntities.Keys.Except(currentEntities.Keys))
            differences.Add($"entity only in snapshot: {name}");
        foreach (var name in currentEntities.Keys.Except(snapshotEntities.Keys))
            differences.Add($"entity only in model: {name}");

        foreach (var name in snapshotEntities.Keys.Intersect(currentEntities.Keys))
        {
            var before = DescribeEntity(snapshotEntities[name]);
            var after = DescribeEntity(currentEntities[name]);
            foreach (var line in before.Except(after))
                differences.Add($"{name} snapshot: {line}");
            foreach (var line in after.Except(before))
                differences.Add($"{name} model: {line}");
        }

        return differences;
    }

    private static HashSet<string> DescribeEntity(IReadOnlyEntityType entity)
    {
        var lines = new HashSet<string> { $"table={entity.GetTableName()}" };

        foreach (var property in entity.GetProperties())
            lines.Add(
                $"property {property.Name} " +
                $"column={property.GetColumnType()} maxLength={property.GetMaxLength()} " +
                $"precision={property.GetPrecision()} scale={property.GetScale()} " +
                $"nullable={property.IsNullable} pk={property.IsPrimaryKey()}");

        foreach (var index in entity.GetIndexes())
            lines.Add(
                $"index ({string.Join(",", index.Properties.Select(p => p.Name))}) " +
                $"unique={index.IsUnique} filter={index.GetFilter()}");

        foreach (var foreignKey in entity.GetForeignKeys())
            lines.Add(
                $"fk ({string.Join(",", foreignKey.Properties.Select(p => p.Name))}) " +
                $"-> {foreignKey.PrincipalEntityType.Name} " +
                $"delete={foreignKey.DeleteBehavior} required={foreignKey.IsRequired}");

        return lines;
    }
}
