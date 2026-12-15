using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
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

        // رسالة الفشل بتسمي العمليات المختلفة بالحرف، عشان إصلاح
        // الـsnapshot ما يبقاش تخمين
        var snapshotModel = context.GetService<IModelRuntimeInitializer>()
            .Initialize(context.GetService<IMigrationsAssembly>().ModelSnapshot!.Model);
        var differences = context.GetService<IMigrationsModelDiffer>()
            .GetDifferences(
                snapshotModel.GetRelationalModel(),
                context.GetService<IDesignTimeModel>().Model.GetRelationalModel())
            .Select(op => op.ToString())
            .ToList();

        Assert.True(differences.Count == 0,
            "Model differs from snapshot: " + string.Join(" | ", differences));
        Assert.False(context.Database.HasPendingModelChanges());
    }
}
