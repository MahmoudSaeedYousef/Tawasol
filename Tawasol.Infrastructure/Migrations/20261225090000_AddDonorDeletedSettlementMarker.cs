using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDonorDeletedSettlementMarker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // طلب دفع معلّق اتحذف حساب متبرعه واتمسح إيصاله:
            // علامة واضحة للحكيم يحسمه بنفسه (قرار 18)
            migrationBuilder.AddColumn<DateTime>(
                name: "DonorDeletedAtUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DonorDeletedAtUtc",
                table: "Donations");
        }
    }
}
