using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BackfillCasePledgedAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // باك-فيل: المتعهد بيه لكل الحالات الموجودة = مجموع التبرعات المالية
            // المعلقة. من غير كده، تبرعات اتعملت قبل ميزة المتعهد الفوري كانت
            // هتفضل مش محسوبة.
            // مهم: Status وType متخزنين nvarchar (HasConversion<string> في
            // DonationConfiguration)، فالمقارنة بالنص زي ما EF بيعمل بالظبط
            // ([Status] = N'Pending'). أي مقارنة برقم بتفشل على الداتابيز الحقيقية.
            // آمن للتكرار: بيعيد الحساب من الأول كل مرة.
            migrationBuilder.Sql(@"
UPDATE c
SET c.PledgedAmount = ISNULL(p.Total, 0)
FROM [Cases] c
LEFT JOIN (
    SELECT d.CaseId, SUM(d.Amount) AS Total
    FROM [Donations] d
    WHERE d.Status = N'Pending' AND d.Type = N'Financial' AND d.CaseId IS NOT NULL
    GROUP BY d.CaseId
) p ON p.CaseId = c.Id;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
