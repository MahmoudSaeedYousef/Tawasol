using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDonationReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReceiptContentType",
                table: "Donations",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReceiptUploadedAt",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptUrl",
                table: "Donations",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceiptContentType",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "ReceiptUploadedAt",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "ReceiptUrl",
                table: "Donations");
        }
    }
}
