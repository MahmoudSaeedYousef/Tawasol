using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueUserPhoneNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // رقم الهاتف هو اسم الدخول، فمينفعش يتكرر لحسابين.
            // لو فيه تكرارات موجودة في الداتابيز، الـ migration دي هتفشل:
            // شغّل B81-duplicate-phones.sql الأول ونضّف المكرر.
            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_PhoneNumber",
                table: "AspNetUsers",
                column: "PhoneNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_PhoneNumber",
                table: "AspNetUsers");
        }
    }
}
