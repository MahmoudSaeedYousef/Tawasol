using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGuestDeviceHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GuestDeviceHash",
                table: "Donations",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Donations_GuestDeviceHash_CreatedAt",
                table: "Donations",
                columns: new[] { "GuestDeviceHash", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Donations_GuestDeviceHash_CreatedAt",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "GuestDeviceHash",
                table: "Donations");
        }
    }
}
