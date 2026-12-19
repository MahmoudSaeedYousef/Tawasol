using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDonationSuspensionAndProofReminder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // تعليق عملية الدفع من الحكيم لنقص مرفقات + تذكير
            // الحكيم بعد الإيصال (قرارات 3 و4 وتعليق الدفع)
            migrationBuilder.AddColumn<DateTime>(
                name: "AttachmentsCompletedAtUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletionDeadlineUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletionReminderSentAtUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HakimReminderSentAt",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuspendedAtUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuspensionReason",
                table: "Donations",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuspensionReturnedAtUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            // تذكير واحد قبل مهلة إثبات التعهد العيني (قرار 8)
            migrationBuilder.AddColumn<DateTime>(
                name: "ProofReminderSentAtUtc",
                table: "InKindDonations",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AttachmentsCompletedAtUtc",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "CompletionDeadlineUtc",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "CompletionReminderSentAtUtc",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "HakimReminderSentAt",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SuspendedAtUtc",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SuspensionReason",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SuspensionReturnedAtUtc",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "ProofReminderSentAtUtc",
                table: "InKindDonations");
        }
    }
}
