using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPledgedAmountAndDonationConfirmationWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ConfirmDeadline",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExtendedAt",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinalReminderSentAt",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "Donations",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReminderSentAt",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PledgedAmount",
                table: "Cases",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConfirmDeadline",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "ExtendedAt",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "FinalReminderSentAt",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "ReminderSentAt",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "PledgedAmount",
                table: "Cases");
        }
    }
}
