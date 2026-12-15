using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FixCasePledgedAmountPrecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // العمود نفسه decimal(18,2) من migration إضافة PledgedAmount،
            // لكن إعداد الدقة كان ناقص في الموديل فاختلف عن الـsnapshot
            // ووقف MigrateAsync عند إقلاع السيرفر. الـmigration دي بتثبت
            // الدقة في الموديل والـsnapshot من غير تغيير فعلي في العمود.
            // فهرس UserId المفرد على Notifications موجود في الـsnapshot
            // ومش موجود في الموديل (الفهارس المركبة UserId+... بتغطيه)،
            // وهو اختلاف تاني كان هيوقف الإقلاع لوحده.
            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId",
                table: "Notifications");

            migrationBuilder.AlterColumn<decimal>(
                name: "PledgedAmount",
                table: "Cases",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "PledgedAmount",
                table: "Cases",
                type: "decimal(18,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId",
                table: "Notifications",
                column: "UserId");
        }
    }
}
