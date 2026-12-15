using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDonationHoldsAndSurplusDonations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // فائض مستني قرار الحكيم على التبرع نفسه: علم واضح والحالة
            // المقصودة وسبب الفائض، وCaseId بيبقى null فما يدخلش في
            // متبقي الحالة. التبرعات القديمة كلها مش فائض.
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

            // حجز مبلغ مؤقت قبل التحويل بره السيستم: بيخصم من المتاح
            // طول مهلته القصيرة، وبعدين يتحوّل لتعهد أو يتلغي/ينتهي.
            migrationBuilder.CreateTable(
                name: "DonationHolds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConvertedDonationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DonorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExtensionsUsed = table.Column<int>(type: "int", nullable: false),
                    GuestDeviceHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    GuestFingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    OwnerKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    TransferMethodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TransferMethodKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DonationHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DonationHolds_AspNetUsers_DonorId",
                        column: x => x.DonorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DonationHolds_Cases_CaseId",
                        column: x => x.CaseId,
                        principalTable: "Cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DonationHolds_TransferMethods_TransferMethodId",
                        column: x => x.TransferMethodId,
                        principalTable: "TransferMethods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Donations_IsSurplus_Status",
                table: "Donations",
                columns: new[] { "IsSurplus", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Donations_SurplusIntendedCaseId",
                table: "Donations",
                column: "SurplusIntendedCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_CaseId",
                table: "DonationHolds",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_CaseId_OwnerKey",
                table: "DonationHolds",
                columns: new[] { "CaseId", "OwnerKey" },
                unique: true,
                filter: "[Status] = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_CaseId_Status_ExpiresAtUtc",
                table: "DonationHolds",
                columns: new[] { "CaseId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_ConvertedDonationId",
                table: "DonationHolds",
                column: "ConvertedDonationId",
                unique: true,
                filter: "[ConvertedDonationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_DonorId",
                table: "DonationHolds",
                column: "DonorId");

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_IdempotencyKey",
                table: "DonationHolds",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_Status_ExpiresAtUtc",
                table: "DonationHolds",
                columns: new[] { "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DonationHolds_TransferMethodId",
                table: "DonationHolds",
                column: "TransferMethodId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DonationHolds");

            migrationBuilder.DropIndex(
                name: "IX_Donations_IsSurplus_Status",
                table: "Donations");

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
