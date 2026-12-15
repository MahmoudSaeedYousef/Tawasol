using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSurplusResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // مصير الفائض المسجل بكود دفع: مستني قرار، اتحوّل لحالة
            // تانية بموافقة المتبرع، اتطلب استرداده، اتسترد بره
            // التطبيق، أو الحكيم قبله/رفضه. والحالة اللي اتحوّل
            // لها ووقت طلب الاسترداد والحسم لمتابعة الحكيم بالكود.
            migrationBuilder.AddColumn<string>(
                name: "SurplusResolution",
                table: "Donations",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<Guid>(
                name: "SurplusRedirectedToCaseId",
                table: "Donations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SurplusRefundRequestedAtUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SurplusResolvedAtUtc",
                table: "Donations",
                type: "datetime2",
                nullable: true);

            // فائض اتسجل قبل الميزة: المعلّق لسه مستني قرار،
            // والمعتمد قبله الحكيم كعام، والمرفوض رفضه الحكيم.
            migrationBuilder.Sql(
                "UPDATE Donations SET SurplusResolution = 'PendingDecision' " +
                "WHERE IsSurplus = 1 AND Status = 'Pending'");
            migrationBuilder.Sql(
                "UPDATE Donations SET SurplusResolution = 'AcceptedByHakim' " +
                "WHERE IsSurplus = 1 AND Status IN ('Verified', 'Delivered')");
            migrationBuilder.Sql(
                "UPDATE Donations SET SurplusResolution = 'RejectedByHakim' " +
                "WHERE IsSurplus = 1 AND Status = 'Rejected'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SurplusResolution",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SurplusRedirectedToCaseId",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SurplusRefundRequestedAtUtc",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SurplusResolvedAtUtc",
                table: "Donations");
        }
    }
}
