using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRegistrationApprovalAndPasswordReset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // موافقة الحكيم على التسجيل (قرار 2): الحسابات القائمة
            // بتاخد Approved افتراضيًا فمحدش قائم بيتحبس منتظر،
            // والتسجيل الجديد بس هو اللي بيبدأ PendingApproval.
            migrationBuilder.AddColumn<string>(
                name: "RegistrationStatus",
                table: "AspNetUsers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.AddColumn<DateTime>(
                name: "RegistrationReviewedAt",
                table: "AspNetUsers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RegistrationReviewedBy",
                table: "AspNetUsers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationRejectedReason",
                table: "AspNetUsers",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_RegistrationStatus",
                table: "AspNetUsers",
                column: "RegistrationStatus");

            // طلبات استرداد كلمة السر عند الحكيم (قرار 12): الرابط
            // نفسه ما بيتخزنش، هاش SHA-256 بس وبمهلة 30 دقيقة.
            migrationBuilder.CreateTable(
                name: "PasswordResetRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    TokenExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UsedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordResetRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PasswordResetRequests_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetRequests_Status",
                table: "PasswordResetRequests",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetRequests_TokenHash",
                table: "PasswordResetRequests",
                column: "TokenHash");

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetRequests_UserId_RequestedAtUtc",
                table: "PasswordResetRequests",
                columns: new[] { "UserId", "RequestedAtUtc" });

            // توحيد صيغة رقم الموبايل القائم (قرار 11): +2010… و
            // 002010… و2010… بيبقوا 010… في الرقم واسم الدخول
            // وصيغته الموحدة معًا. الصف اللي صيغته الموحدة واخدها
            // حساب تاني أصلًا ما بيتلمسش: مفيش دمج صامت لحسابين،
            // والتعارض بيتحسم يدويًا من الحكيم (الدخول والتسجيل
            // بيدوروا بكل الصيغ فمحدش بيتحبس).
            migrationBuilder.Sql(@"
UPDATE u
SET u.PhoneNumber = '0' + RIGHT(u.PhoneNumber, 10),
    u.UserName = '0' + RIGHT(u.PhoneNumber, 10),
    u.NormalizedUserName = '0' + RIGHT(u.PhoneNumber, 10)
FROM AspNetUsers u
WHERE (
        (LEN(u.PhoneNumber) = 13 AND u.PhoneNumber LIKE '+20[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]')
        OR (LEN(u.PhoneNumber) = 14 AND u.PhoneNumber LIKE '0020[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]')
        OR (LEN(u.PhoneNumber) = 12 AND u.PhoneNumber LIKE '20[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]')
      )
  AND NOT EXISTS (
        SELECT 1 FROM AspNetUsers other
        WHERE other.Id <> u.Id
          AND (other.PhoneNumber = '0' + RIGHT(u.PhoneNumber, 10)
               OR other.UserName = '0' + RIGHT(u.PhoneNumber, 10)
               OR other.NormalizedUserName = '0' + RIGHT(u.PhoneNumber, 10))
      );");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "PasswordResetRequests");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_RegistrationStatus",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(name: "RegistrationStatus", table: "AspNetUsers");
            migrationBuilder.DropColumn(name: "RegistrationReviewedAt", table: "AspNetUsers");
            migrationBuilder.DropColumn(name: "RegistrationReviewedBy", table: "AspNetUsers");
            migrationBuilder.DropColumn(name: "RegistrationRejectedReason", table: "AspNetUsers");
        }
    }
}
