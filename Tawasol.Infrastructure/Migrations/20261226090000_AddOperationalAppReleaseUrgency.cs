using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOperationalAppReleaseUrgency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // درجة إلزام تشغيلية يضبطها الحكيم من الإدارة بره توقيع
            // البيان (قرار محمود 2026-12-20). عمودان nullable
            // بقيمة null افتراضيًا: النشر نفسه ما يغيّرش أي سلوك،
            // والدرجة الموقّعة تفضل هي الفعالة لحد قرار من الحكيم.
            migrationBuilder.AddColumn<DateTime>(
                name: "OperationalForceFromUtc",
                table: "AppReleaseManifests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OperationalUrgency",
                table: "AppReleaseManifests",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OperationalForceFromUtc",
                table: "AppReleaseManifests");

            migrationBuilder.DropColumn(
                name: "OperationalUrgency",
                table: "AppReleaseManifests");
        }
    }
}
