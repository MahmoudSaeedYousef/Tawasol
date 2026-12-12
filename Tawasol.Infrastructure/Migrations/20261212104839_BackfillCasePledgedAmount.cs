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
            // المعلقة (Pending = 0، Financial = 0). من غير كده، تبرعات اتعملت قبل
            // ميزة المتعهد الفوري كانت هتفضل مش محسوبة.
            migrationBuilder.Sql(@"
UPDATE c
SET c.PledgedAmount = ISNULL(p.Total, 0)
FROM [Cases] c
LEFT JOIN (
    SELECT CaseId, SUM(Amount) AS Total
    FROM [Donations]
    WHERE Status = 0 AND Type = 0 AND CaseId IS NOT NULL
    GROUP BY CaseId
) p ON p.CaseId = c.Id;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
