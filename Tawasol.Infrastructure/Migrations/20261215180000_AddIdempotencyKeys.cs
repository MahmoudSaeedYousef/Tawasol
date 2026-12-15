using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIdempotencyKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // مفتاح منع تكرار الإنشاء من العميل، متخزن على السجل نفسه.
            // nullable: الطلبات القديمة من غير مفتاح بتفضل شغالة زي ما هي،
            // والفهرس الفريد مفلتر فالصفوف اللي من غير مفتاح ما تتعارضش.
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey", table: "Cases", type: "nvarchar(200)", maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey", table: "Donations", type: "nvarchar(200)", maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey", table: "InKindDonations", type: "nvarchar(200)", maxLength: 200, nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cases_IdempotencyKey", table: "Cases", column: "IdempotencyKey",
                unique: true, filter: "[IdempotencyKey] IS NOT NULL");
            migrationBuilder.CreateIndex(
                name: "IX_Donations_IdempotencyKey", table: "Donations", column: "IdempotencyKey",
                unique: true, filter: "[IdempotencyKey] IS NOT NULL");
            migrationBuilder.CreateIndex(
                name: "IX_InKindDonations_IdempotencyKey", table: "InKindDonations", column: "IdempotencyKey",
                unique: true, filter: "[IdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Cases_IdempotencyKey", table: "Cases");
            migrationBuilder.DropIndex(name: "IX_Donations_IdempotencyKey", table: "Donations");
            migrationBuilder.DropIndex(name: "IX_InKindDonations_IdempotencyKey", table: "InKindDonations");
            migrationBuilder.DropColumn(name: "IdempotencyKey", table: "Cases");
            migrationBuilder.DropColumn(name: "IdempotencyKey", table: "Donations");
            migrationBuilder.DropColumn(name: "IdempotencyKey", table: "InKindDonations");
        }
    }
}
