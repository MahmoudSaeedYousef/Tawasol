using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInKindDonationProof : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ProofDeadline",
                table: "InKindDonations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofPhotoUrl",
                table: "InKindDonations",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ProofSubmittedAt",
                table: "InKindDonations",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProofDeadline",
                table: "InKindDonations");

            migrationBuilder.DropColumn(
                name: "ProofPhotoUrl",
                table: "InKindDonations");

            migrationBuilder.DropColumn(
                name: "ProofSubmittedAt",
                table: "InKindDonations");
        }
    }
}
