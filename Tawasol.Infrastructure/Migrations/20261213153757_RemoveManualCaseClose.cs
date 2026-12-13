using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <summary>
    /// الإقفال اليدوي اتشال من النظام: الحالة بقت بتتكمل تلقائي (Fulfilled) لما
    /// التحصيل المؤكد يوصل الهدف أو كل بنودها تتسلم. الـStatus متخزن كنص، فأي
    /// صف قديم فيه Closed لازم يتحول قبل ما القيمة تتشال من الـenum، وإلا القراءة
    /// هتفشل. الأعمدة ClosedBy / ClosedAt / CompletionNote بتفضل في الداتابيز
    /// كسجل تاريخي ومفيش أي كود بيكتبها تاني.
    /// </summary>
    public partial class RemoveManualCaseClose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1) الحالة اللي اتقفلت يدوي وهي مكتملة أصلاً: تفضل مكتملة بنفس وقتها
            // 2) الحالة اللي اتقفلت يدوي وهي مش مكتملة: بتتحول مكتملة بوقت الإقفال
            //    (قرار محمود: المسارين يتوحدوا في Fulfilled)
            migrationBuilder.Sql(@"
UPDATE [Cases]
SET [Status] = N'Fulfilled',
    [FulfilledAt] = COALESCE([FulfilledAt], [ClosedAt], SYSUTCDATETIME())
WHERE [Status] = N'Closed';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // رجوع الصفوف اللي كانت مقفولة يدوي بس: ClosedAt هو العلامة الوحيدة
            // اللي فاضلة، لأن وقت الإقفال محفوظ فيه.
            migrationBuilder.Sql(@"
UPDATE [Cases]
SET [Status] = N'Closed'
WHERE [ClosedAt] IS NOT NULL
  AND [Status] = N'Fulfilled';");
        }
    }
}
