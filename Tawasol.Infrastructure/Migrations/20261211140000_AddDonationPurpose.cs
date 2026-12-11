using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDonationPurpose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // غرض التبرع المالي: 1 = زكاة مال، 2 = زكاة فطر، 3 = صدقة، 4 = تشغيل المنصة.
            // كل التبرعات القديمة بتاخد 3 (صدقة)، وده الافتراضي في الدومين كمان.
            migrationBuilder.AddColumn<int>(
                name: "DonationPurpose",
                table: "Donations",
                type: "int",
                nullable: false,
                defaultValue: 3);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DonationPurpose",
                table: "Donations");
        }
    }
}
