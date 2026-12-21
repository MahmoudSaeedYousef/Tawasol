using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Tawasol.Infrastructure.Migrations;
using Xunit;

namespace Tawasol.Tests.Persistence;

// الميجريشن اللي بتبدل الرقم الشخصي المبذور برقم تجريبي واضح قبل
// الإطلاق: التحديث مشروط بالقيمة القديمة بالحرف، وحالة تشغيل
// فودافون كاش وسجل التغييرات ولقطات التبرعات بره التحديث خالص.
public class SampleNumberMigrationTests
{
    // الرقم السابق متقسم عشان ما يتنشرش كامل في اختبار جديد؛
    // الميجريشن نفسها فيها القيمة في شرط التحديث.
    private static readonly string PreviousLocal = "0103" + "3187700";
    private static readonly string PreviousInternational = "20" + PreviousLocal[1..];

    [Fact]
    public void Up_updates_only_the_previous_seeded_values_to_the_sample()
    {
        var operations = new ProbeMigration().UpOperations();

        Assert.Equal(3, operations.Count);
        Assert.All(operations, operation => Assert.IsType<SqlOperation>(operation));
        var sql = string.Join("\n", operations.Cast<SqlOperation>().Select(operation => operation.Sql));

        Assert.Contains("[Key] = N'support.whatsappNumber'", sql);
        Assert.Contains($"[Value] = N'{PreviousInternational}'", sql);
        Assert.Contains("[Value] = N'201000000000'", sql);

        Assert.Contains("[Key] = N'support.whatsappDisplay'", sql);
        Assert.Contains($"[Value] = N'{PreviousLocal}'", sql);
        Assert.Contains("[Value] = N'01000000000'", sql);

        Assert.Contains("[Kind] = N'VodafoneCash'", sql);
        Assert.Contains($"[Number] = N'{PreviousLocal}'", sql);
        Assert.Contains("[Number] = N'01000000000'", sql);

        // مفيش تعطيل ولا لمس للسجل أو لقطات التبرعات
        Assert.DoesNotContain("IsEnabled", sql);
        Assert.DoesNotContain("TransferMethodChangeLogs", sql);
        Assert.DoesNotContain("Donations", sql);
    }

    [Fact]
    public void Down_does_not_restore_the_previous_number()
    {
        Assert.Empty(new ProbeMigration().DownOperations());
    }

    private sealed class ProbeMigration : UseSampleSupportAndTransferNumber
    {
        public IReadOnlyList<MigrationOperation> UpOperations()
        {
            var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
            Up(builder);
            return builder.Operations;
        }

        public IReadOnlyList<MigrationOperation> DownOperations()
        {
            var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
            Down(builder);
            return builder.Operations;
        }
    }
}
