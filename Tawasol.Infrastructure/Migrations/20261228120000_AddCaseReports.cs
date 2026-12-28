using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // بلاغات «بلّغ عن حالة» (قرار محمود 2026-12-28): بلاغ
            // خفيف من زائر/مستخدم عادي عن أسرة محتاجة، بيروح للحكيم
            // بس ومش بيتنشر ومش بيتحول لحالة تلقائياً. عنوان الشبكة
            // ما بيتخزنش خام: هاش SHA-256 بس لحد البلاغات اليومي.
            // مفتاح الاستقبال caseReports.enabled مالوش صف مبذور:
            // غياب الصف معناه الاستقبال شغال (الافتراضي true)،
            // والحكيم بيقفله ويفتحه من إعداداته.
            migrationBuilder.CreateTable(
                name: "CaseReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FamilyName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContactPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Area = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NeedSummary = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    FamilyConsent = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StatusUpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IpHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaseReports", x => x.Id);
                });

            // حد الرقم وتنبيه التكرار برقم التواصل، وقايمة الحكيم
            // وعدّاد الجديد بالحالة والأحدث أولاً، وحد العنوان
            // اليومي بالهاش والوقت
            migrationBuilder.CreateIndex(
                name: "IX_CaseReports_ContactPhone",
                table: "CaseReports",
                column: "ContactPhone");

            migrationBuilder.CreateIndex(
                name: "IX_CaseReports_Status_CreatedAt",
                table: "CaseReports",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CaseReports_IpHash_CreatedAt",
                table: "CaseReports",
                columns: new[] { "IpHash", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CaseReports");
        }
    }
}
