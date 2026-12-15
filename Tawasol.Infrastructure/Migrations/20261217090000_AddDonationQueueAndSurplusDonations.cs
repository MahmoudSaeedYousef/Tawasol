using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDonationQueueAndSurplusDonations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // فائض مستني قرار الحكيم على التبرع نفسه: علم واضح والحالة
            // المقصودة وسبب الفائض، وCaseId بيبقى null فما يدخلش في
            // متبقي الحالة. كود الدفع هو الكود المرجعي الموجود.
            migrationBuilder.AddColumn<bool>(
                name: "IsSurplus",
                table: "Donations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "SurplusIntendedCaseId",
                table: "Donations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SurplusReason",
                table: "Donations",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            // طابور دفع الحالة اللي باقي عليها ٢٥٪ أو أقل: مكان لكل
            // متبرع، واحد نشط بس له ٣ دقائق، والصف بيتحفظ بعد الدور
            // كجمهور مهتم لغرض إبلاغ إعادة الفتح بس.
            migrationBuilder.CreateTable(
                name: "DonationQueueEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActivatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedDonationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DonorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GuestDeviceHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    GuestFingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    JoinedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OwnerKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DonationQueueEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DonationQueueEntries_AspNetUsers_DonorId",
                        column: x => x.DonorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DonationQueueEntries_Cases_CaseId",
                        column: x => x.CaseId,
                        principalTable: "Cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Donations_SurplusIntendedCaseId",
                table: "Donations",
                column: "SurplusIntendedCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_DonationQueueEntries_CaseId",
                table: "DonationQueueEntries",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_DonationQueueEntries_CaseId_OwnerKey",
                table: "DonationQueueEntries",
                columns: new[] { "CaseId", "OwnerKey" },
                unique: true,
                filter: "[Status] IN ('Waiting', 'Active')");

            migrationBuilder.CreateIndex(
                name: "IX_DonationQueueEntries_CaseId_Status_JoinedAtUtc",
                table: "DonationQueueEntries",
                columns: new[] { "CaseId", "Status", "JoinedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DonationQueueEntries_CompletedDonationId",
                table: "DonationQueueEntries",
                column: "CompletedDonationId",
                unique: true,
                filter: "[CompletedDonationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DonationQueueEntries_DonorId",
                table: "DonationQueueEntries",
                column: "DonorId");

            migrationBuilder.CreateIndex(
                name: "IX_DonationQueueEntries_IdempotencyKey",
                table: "DonationQueueEntries",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DonationQueueEntries_Status_ExpiresAtUtc",
                table: "DonationQueueEntries",
                columns: new[] { "Status", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DonationQueueEntries");

            migrationBuilder.DropIndex(
                name: "IX_Donations_SurplusIntendedCaseId",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "IsSurplus",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SurplusIntendedCaseId",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "SurplusReason",
                table: "Donations");
        }
    }
}
