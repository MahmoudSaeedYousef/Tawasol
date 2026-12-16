using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CreateCasePhase1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // وسيلة تواصل المستفيد وعنوانه وإقرار موافقة المقدّم
            // (قرارات 2026-12-16). الأعمدة اختيارية/افتراضية عشان
            // الحالات القديمة، والإلزام في الـvalidator عند الإنشاء.
            migrationBuilder.AddColumn<string>(
                name: "BeneficiaryAddress",
                table: "Cases",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BeneficiaryContact",
                table: "Cases",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ConsentAcknowledged",
                table: "Cases",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // تصنيف المرفق: 0 صورة عرض، 1 مستند إثبات حساس.
            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "CaseAttachment",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // تصنيف المرفقات القديمة بالحذر الآمن: مرفقات الحالة الطبية
            // (4) والغارمات (3) كانت إلزامية كإثبات (فاتورة/إثبات سداد)
            // فكلها مستندات إثبات، وباقي الأنواع صورها اختيارية للعرض
            // فبتفضل صور عرض. الحكيم يقدر يعيد تصنيف أي مرفق بعد كده.
            // والمستند بيفقد الغلاف لو كان مختاراً افتراضياً قبل كده.
            migrationBuilder.Sql(@"
UPDATE [CaseAttachment]
SET [Kind] = 1, [IsDefault] = 0
FROM [CaseAttachment] AS a
INNER JOIN [Cases] AS c ON c.[Id] = a.[CaseId]
WHERE c.[CaseType] IN (3, 4);");

            // مصدر الدخل وحالة السكن اتحذفوا خالص من البيانات والعرض:
            // المفاتيح بتتشال من ExtraDetails القديمة نفسها.
            migrationBuilder.Sql(@"
UPDATE [Cases]
SET [ExtraDetails] = JSON_MODIFY(
        JSON_MODIFY(
            JSON_MODIFY(
                JSON_MODIFY([ExtraDetails], '$.incomeSource', NULL),
                '$.housingStatus', NULL),
            '$.IncomeSource', NULL),
        '$.HousingStatus', NULL)
WHERE ISJSON([ExtraDetails]) = 1
  AND ([ExtraDetails] LIKE '%incomeSource%'
       OR [ExtraDetails] LIKE '%housingStatus%');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BeneficiaryAddress",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "BeneficiaryContact",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ConsentAcknowledged",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "CaseAttachment");
        }
    }
}
