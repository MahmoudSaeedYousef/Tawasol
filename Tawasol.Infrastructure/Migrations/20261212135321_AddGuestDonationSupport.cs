using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGuestDonationSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "DonorId",
                table: "Donations",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "GuestFingerprint",
                table: "Donations",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsGuestDonation",
                table: "Donations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceCode",
                table: "Donations",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Donations_GuestFingerprint_CreatedAt",
                table: "Donations",
                columns: new[] { "GuestFingerprint", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Donations_ReferenceCode",
                table: "Donations",
                column: "ReferenceCode",
                unique: true,
                filter: "[ReferenceCode] IS NOT NULL");

            // قاعدة الهوية على مستوى الداتابيز كمان، مش في الدومين بس:
            // كل تبرع إما لحساب مسجل (DonorId) أو تبرع ضيف بكود مرجعي، مش الاتنين مع بعض.
            migrationBuilder.Sql(@"
ALTER TABLE [Donations] ADD CONSTRAINT [CK_Donations_DonorOrGuest] CHECK (
    ([IsGuestDonation] = 0 AND [DonorId] IS NOT NULL)
    OR ([IsGuestDonation] = 1 AND [DonorId] IS NULL AND [ReferenceCode] IS NOT NULL)
);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE [Donations] DROP CONSTRAINT [CK_Donations_DonorOrGuest];");

            migrationBuilder.DropIndex(
                name: "IX_Donations_GuestFingerprint_CreatedAt",
                table: "Donations");

            migrationBuilder.DropIndex(
                name: "IX_Donations_ReferenceCode",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "GuestFingerprint",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "IsGuestDonation",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "ReferenceCode",
                table: "Donations");

            migrationBuilder.AlterColumn<Guid>(
                name: "DonorId",
                table: "Donations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);
        }
    }
}
