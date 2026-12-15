using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExtendAppSettingsAndSeedPublicSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // الجدول كان مفتاح/قيمة بس. الشاشة محتاجة تعرف نوع القيمة ومجموعتها
            // ووصفها، عشان تعرضها في مكانها الصح من غير ما تعرف المفاتيح.
            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "AppSettings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Group",
                table: "AppSettings",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "general");

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "AppSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "string");

            migrationBuilder.CreateIndex(
                name: "IX_AppSettings_Group",
                table: "AppSettings",
                column: "Group");

            // الصف الموجود (فحص موقع التسليم) بياخد مجموعته ونوعه ووصفه
            migrationBuilder.Sql(@"UPDATE [AppSettings]
SET [Group] = N'operations',
    [Type] = N'bool',
    [Description] = N'قفل/فتح فحص موقع التسليم عند تأكيد التسليم'
WHERE [Key] = N'Delivery:LocationVerification:Enabled';");

            // البذر: نفس القيم اللي كانت مكتوبة في التطبيق بالظبط
            // (support_contact.dart والـarb)، عشان ما يتغيرش أي نص بعد النشر.
            var seededAt = new DateTime(2026, 12, 15, 11, 0, 0, DateTimeKind.Utc);

            migrationBuilder.InsertData(
                table: "AppSettings",
                columns: new[] { "Key", "Value", "Type", "Group", "Description", "UpdatedAt", "UpdatedBy" },
                values: new object[]
                {
                    "support.whatsappNumber", "201033187700", "string", "contact",
                    "رقم واتساب الدعم بالصيغة الدولية من غير +", seededAt, null
                });

            migrationBuilder.InsertData(
                table: "AppSettings",
                columns: new[] { "Key", "Value", "Type", "Group", "Description", "UpdatedAt", "UpdatedBy" },
                values: new object[]
                {
                    "support.whatsappDisplay", "01033187700", "string", "contact",
                    "الرقم اللي بيتعرض للمستخدم في الواجهة", seededAt, null
                });

            migrationBuilder.InsertData(
                table: "AppSettings",
                columns: new[] { "Key", "Value", "Type", "Group", "Description", "UpdatedAt", "UpdatedBy" },
                values: new object[]
                {
                    "village.name", "زاوية البقلي", "string", "identity",
                    "اسم القرية زي ما بيتكتب في النصوص", seededAt, null
                });

            migrationBuilder.InsertData(
                table: "AppSettings",
                columns: new[] { "Key", "Value", "Type", "Group", "Description", "UpdatedAt", "UpdatedBy" },
                values: new object[]
                {
                    "committee.name", "لجنة زكاة زاوية البقلي", "string", "identity",
                    "اسم اللجنة الكامل زي ما بيتكتب في النصوص", seededAt, null
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DELETE FROM [AppSettings]
WHERE [Key] IN (N'support.whatsappNumber', N'support.whatsappDisplay', N'village.name', N'committee.name');");

            migrationBuilder.DropIndex(
                name: "IX_AppSettings_Group",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "Group",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "AppSettings");
        }
    }
}
